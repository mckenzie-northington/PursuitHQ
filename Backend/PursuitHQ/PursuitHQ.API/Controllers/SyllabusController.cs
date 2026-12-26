using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;
using PursuitHQ.API.DTOs;
using PursuitHQ.API.DTOs.Syllabus;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;

namespace PursuitHQ.API.Controllers
{
    /// <summary>
    /// Syllabus import, in two steps that never merge: <c>extract</c> reads
    /// the syllabus and returns a table to review, saving nothing; and
    /// <c>confirm</c> saves the rows the student kept, all or none.
    ///
    /// Imported items are Assignment rows, so they appear on the calendar,
    /// the dashboard and in reminders exactly like hand-entered ones - the
    /// calendar draws assignments itself, so no CalendarEvent is created.
    /// </summary>
    [Route("api/courses/{courseId:int}/syllabus")]
    public class SyllabusController : ApiControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly IFileStorageService _storage;
        private readonly ITextExtractionService _textExtraction;
        private readonly ISyllabusAiService _syllabusAi;
        private readonly IEntitlementService _entitlements;
        private readonly ICreationNotifier _notifier;
        private readonly ILogger<SyllabusController> _logger;

        public SyllabusController(
            ApplicationDbContext db,
            IFileStorageService storage,
            ITextExtractionService textExtraction,
            ISyllabusAiService syllabusAi,
            IEntitlementService entitlements,
            ICreationNotifier notifier,
            ILogger<SyllabusController> logger)
        {
            _db = db;
            _storage = storage;
            _textExtraction = textExtraction;
            _syllabusAi = syllabusAi;
            _entitlements = entitlements;
            _notifier = notifier;
            _logger = logger;
        }

        [EnableRateLimiting("ai")]
        [HttpPost("extract")]
        public async Task<ActionResult<SyllabusPreviewDto>> Extract(
            int courseId, ExtractSyllabusDto dto, CancellationToken ct)
        {
            var course = await OwnedCourseAsync(courseId, ct);
            if (course is null) return NotFound(CourseNotFound());

            if (!_syllabusAi.IsConfigured)
            {
                return StatusCode(503, new ApiErrorDto(
                    "AiNotConfigured",
                    "AI is not set up on this server. You can still add assignments by hand."));
            }

            var hasText = !string.IsNullOrWhiteSpace(dto.Text);
            if (hasText == (dto.SourceMaterialId is not null))
            {
                return BadRequest(new ApiErrorDto(
                    "NoSource", "Choose a file from this course, or paste the syllabus text."));
            }

            var (read, documentCut, error) = hasText
                ? (dto.Text!, false, (ActionResult?)null)
                : await ReadMaterialAsync(courseId, dto.SourceMaterialId!.Value, ct);

            if (error is not null) return error;

            // ReadMaterialAsync gives text whenever it gives no error.
            var document = read ?? string.Empty;

            // Only the dated parts go to the AI, unless the student asked for
            // the whole thing (usually after a schedule-only read missed
            // something). The filter returns null when it cannot be trusted,
            // and then the whole syllabus is read anyway.
            var schedule = dto.WholeDocument ? null : SyllabusAiService.FindSchedule(document);
            var toRead = schedule ?? document;

            var truncated = documentCut || toRead.Length > SyllabusAiService.MaxSourceCharacters;
            var text = toRead.Length > SyllabusAiService.MaxSourceCharacters
                ? toRead[..SyllabusAiService.MaxSourceCharacters]
                : toRead;

            // Reserved only once there is readable text: a missing file, a scan
            // or an empty paste costs no credit.
            var credit = await _entitlements.ReserveAsync(CurrentUserId, AiFeature.SyllabusImport, ct);
            if (!credit.Granted) return CreditDenied(credit);

            try
            {
                List<SyllabusDraftItem> items;
                try
                {
                    items = await _syllabusAi.ExtractAsync(
                        text!,
                        new SyllabusContext(course.Name, course.Semester, course.StartDate, course.EndDate),
                        ct);
                }
                catch (StudyToolException ex)
                {
                    return StatusCode(502, new ApiErrorDto("ImportFailed", ex.Message));
                }
                catch (HttpRequestException ex)
                {
                    _logger.LogWarning(ex, "AI provider call failed during syllabus import");
                    return StatusCode(502, new ApiErrorDto("AiUnavailable", ex.Message));
                }

                var existing = await ExistingAsync(courseId, ct);

                var preview = new SyllabusPreviewDto
                {
                    CourseId = course.Id,
                    CourseName = course.Name,
                    Truncated = truncated,
                    ScheduleOnly = schedule is not null,
                    CharactersRead = text.Length,
                    CharactersTotal = document.Length,
                    Items = items.Select(i =>
                    {
                        var dup = i.DueDate is { } date
                            ? existing.FirstOrDefault(e =>
                                SyllabusAiService.LooksLikeSame(i.Title, date, e.Title, e.Date))
                            : null;

                        return new SyllabusPreviewItemDto
                        {
                            Title = i.Title,
                            Type = i.Type,
                            DueDate = i.DueDate,
                            DueTime = i.DueTime,
                            DateText = i.DateText,
                            SourceText = i.SourceText,
                            Flags = i.Flags,
                            DuplicateOfId = dup?.Id,
                            DuplicateOfTitle = dup?.Title
                        };
                    }).ToList()
                };

                // The credit is for reading the syllabus, which has now
                // happened, whether or not the student saves anything.
                await _entitlements.CompleteAsync(credit);
                return Ok(preview);
            }
            finally
            {
                await _entitlements.RefundAsync(credit);
            }
        }

        /// <summary>
        /// Saves the reviewed rows. One transaction: a failure part-way leaves
        /// nothing behind, rather than half a syllabus the student then
        /// re-imports on top of.
        /// </summary>
        [HttpPost("confirm")]
        public async Task<ActionResult<ConfirmSyllabusResultDto>> Confirm(
            int courseId, ConfirmSyllabusDto dto, CancellationToken ct)
        {
            var course = await OwnedCourseAsync(courseId, ct);
            if (course is null) return NotFound(CourseNotFound());

            if (dto.Items.Count == 0)
            {
                return BadRequest(new ApiErrorDto("NothingSelected", "Choose at least one item to add."));
            }

            foreach (var item in dto.Items)
            {
                if (string.IsNullOrWhiteSpace(item.Title))
                {
                    return BadRequest(new ApiErrorDto("TitleRequired", "Every item needs a title."));
                }

                if (item.DueDate.Year is < 2000 or > 2100)
                {
                    return BadRequest(new ApiErrorDto(
                        "InvalidDate", $"\"{item.Title.Trim()}\" has a date that is not right. Check the year."));
                }

                if (!Enum.IsDefined(item.Type))
                {
                    return BadRequest(new ApiErrorDto("InvalidType", "One of the items has an unknown type."));
                }
            }

            var existing = await ExistingAsync(courseId, ct);
            var result = new ConfirmSyllabusResultDto();
            var now = DateTime.UtcNow;

            var rows = dto.Items.Select(item =>
            {
                var title = item.Title.Trim();

                if (existing.Any(e => SyllabusAiService.LooksLikeSame(title, item.DueDate, e.Title, e.Date)))
                {
                    result.LikelyDuplicates.Add(title);
                }

                // Later rows in this batch count too: the same exam listed
                // twice in one syllabus is a duplicate as well.
                existing.Add(new ExistingItem(0, title, item.DueDate));

                return new Assignment
                {
                    CourseId = courseId,
                    Title = title,
                    Description = string.IsNullOrWhiteSpace(item.Description) ? null : item.Description.Trim(),
                    Type = item.Type,
                    HasDueTime = item.DueTime is not null,
                    // Wall-clock, like every due date. A date-only item is
                    // stored at 23:59 - see Assignment.HasDueTime.
                    DueDate = item.DueDate.ToDateTime(item.DueTime ?? new TimeOnly(23, 59)),
                    Status = AssignmentStatus.NotStarted,
                    CreatedAt = now
                };
            }).ToList();

            await using (var tx = await _db.Database.BeginTransactionAsync(ct))
            {
                _db.Assignments.AddRange(rows);
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }

            result.Created = rows.Count;

            // One email for the batch, not one per item: a syllabus can be
            // forty rows, and forty "you added an assignment" emails is spam.
            await _notifier.ItemCreatedAsync(
                CurrentUserId, "assignment",
                rows.Count == 1 ? rows[0].Title : $"{rows.Count} items from your syllabus",
                course.Name,
                CancellationToken.None);

            return Ok(result);
        }

        private Task<Course?> OwnedCourseAsync(int courseId, CancellationToken ct) =>
            _db.Courses.FirstOrDefaultAsync(c => c.Id == courseId && c.UserId == CurrentUserId, ct);

        private record ExistingItem(int Id, string Title, DateOnly Date);

        private async Task<List<ExistingItem>> ExistingAsync(int courseId, CancellationToken ct)
        {
            var rows = await _db.Assignments
                .Where(a => a.CourseId == courseId && a.Course!.UserId == CurrentUserId)
                .Select(a => new { a.Id, a.Title, a.DueDate })
                .ToListAsync(ct);

            return rows.Select(a => new ExistingItem(a.Id, a.Title, DateOnly.FromDateTime(a.DueDate))).ToList();
        }

        /// <summary>
        /// The text of a file in this course's materials. Same checks and
        /// messages as the other AI tools that read materials.
        /// </summary>
        private async Task<(string? Text, bool Truncated, ActionResult? Error)> ReadMaterialAsync(
            int courseId, int materialId, CancellationToken ct)
        {
            var material = await _db.StudyMaterials.FirstOrDefaultAsync(
                m => m.Id == materialId && m.UserId == CurrentUserId && m.CourseId == courseId, ct);

            if (material is null)
            {
                return (null, false, NotFound(new ApiErrorDto(
                    "MaterialNotFound", "That file does not exist in this course.")));
            }

            if (!_textExtraction.CanExtract(material.FileName, material.ContentType))
            {
                return (null, false, BadRequest(new ApiErrorDto(
                    "UnsupportedFile", "A syllabus can be read from a PDF, Word or text file.")));
            }

            try
            {
                await using var stream = await _storage.OpenAsync(material.StoredPath, ct);

                var extracted = await _textExtraction.ExtractAsync(
                    stream, material.FileName, material.ContentType,
                    maxCharacters: SyllabusAiService.MaxDocumentCharacters, ct: ct);

                if (extracted.IsEmpty)
                {
                    return (null, false, StatusCode(422, new ApiErrorDto(
                        "NoTextFound",
                        "No readable text was found in that file. A scanned syllabus has no text "
                        + "layer to read - paste the dates in instead, or add them by hand. No "
                        + "credit was used.")));
                }

                return (extracted.Text, extracted.Truncated, null);
            }
            catch (FileNotFoundException)
            {
                return (null, false, NotFound(new ApiErrorDto(
                    "FileMissing", "The stored file could not be found.")));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Could not read syllabus material {Id}", materialId);

                return (null, false, StatusCode(422, new ApiErrorDto(
                    "UnreadableFile",
                    "That file could not be read. Try saving it again as a PDF, or paste the text. "
                    + "No credit was used.")));
            }
        }

        private static ApiErrorDto CourseNotFound() =>
            new("CourseNotFound", "That course does not exist, or it does not belong to you.");
    }
}
