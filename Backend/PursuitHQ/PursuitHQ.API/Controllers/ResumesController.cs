using System.Text.Json;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;
using PursuitHQ.API.DTOs;
using PursuitHQ.API.DTOs.Resumes;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;

namespace PursuitHQ.API.Controllers
{
    /// <summary>
    /// Resumes: built in the app or read in from a file, and checked.
    /// </summary>
    [Route("api/resumes")]
    public class ResumesController : ApiControllerBase
    {
        /// <summary>Resumes are short. A 10MB one is a mistake, not a resume.</summary>
        private const long MaxUploadBytes = 5 * 1024 * 1024;

        private static readonly string[] AllowedExtensions = { ".pdf", ".docx", ".txt", ".md" };

        private static readonly JsonSerializerOptions Json = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly ApplicationDbContext _db;
        private readonly ITextExtractionService _textExtraction;
        private readonly IResumeAiService _resumeAi;
        private readonly IEntitlementService _entitlements;
        private readonly IJobDescriptionFetcher _jobFetcher;
        private readonly ILogger<ResumesController> _logger;

        public ResumesController(
            ApplicationDbContext db,
            ITextExtractionService textExtraction,
            IResumeAiService resumeAi,
            IEntitlementService entitlements,
            IJobDescriptionFetcher jobFetcher,
            ILogger<ResumesController> logger)
        {
            _db = db;
            _textExtraction = textExtraction;
            _resumeAi = resumeAi;
            _entitlements = entitlements;
            _jobFetcher = jobFetcher;
            _logger = logger;
        }

        /// <summary>
        /// Scores this resume against one job description.
        ///
        /// The posting arrives one of three ways - pasted text, a link, or an
        /// uploaded file - and all three end up as the same block of text before
        /// anything else happens. Multipart rather than JSON because one of the
        /// three is a file, and having a single endpoint keeps the three paths
        /// from drifting apart.
        /// </summary>
        [EnableRateLimiting("ai")]
        [HttpPost("{id:int}/match")]
        [RequestSizeLimit(MaxUploadBytes)]
        public async Task<ActionResult<JobMatchDto>> Match(
            int id,
            [FromForm] string? jobText,
            [FromForm] string? jobUrl,
            IFormFile? file,
            CancellationToken ct)
        {
            var resume = await FindAsync(id);
            if (resume is null) return NotFound(NotFoundError());

            if (!_resumeAi.IsConfigured)
            {
                return StatusCode(503, new ApiErrorDto(
                    "AiNotConfigured", "AI is not set up on this server, so this cannot be compared."));
            }

            // The posting is read first, and a link that cannot be read
            // returns here with the paste-it-instead message. No credit is
            // reserved until there is actually something to compare.
            var (posting, error) = await ReadPostingAsync(jobText, jobUrl, file, ct);
            if (error is not null) return error;

            var credit = await _entitlements.ReserveAsync(CurrentUserId, AiFeature.JobMatch, ct);
            if (!credit.Granted) return CreditDenied(credit);

            try
            {
                var match = await _resumeAi.MatchAsync(Deserialise(resume.Content), posting, ct);
                await _entitlements.CompleteAsync(credit);
                return Ok(match);
            }
            catch (StudyToolException ex)
            {
                return StatusCode(502, new ApiErrorDto("MatchFailed", ex.Message));
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "AI provider call failed during job match");
                return StatusCode(502, new ApiErrorDto("AiUnavailable", ex.Message));
            }
            finally
            {
                // No-op once completed; otherwise the credit goes back.
                await _entitlements.RefundAsync(credit);
            }
        }

        /// <summary>
        /// Turns whichever of the three inputs was given into plain text.
        ///
        /// Checked in order of how much the student clearly meant it: text they
        /// typed wins over a file they attached, which wins over a link. Nothing
        /// silently falls through to a different source than the one they used.
        /// </summary>
        private async Task<(string Posting, ActionResult? Error)> ReadPostingAsync(
            string? jobText, string? jobUrl, IFormFile? file, CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(jobText))
            {
                return jobText.Trim().Length < 100
                    ? ("", BadRequest(new ApiErrorDto(
                        "PostingTooShort",
                        "That is too short to compare against. Paste the whole posting, "
                        + "including the requirements.")))
                    : (jobText.Trim(), null);
            }

            if (file is not null && file.Length > 0)
            {
                var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

                if (!AllowedExtensions.Contains(extension))
                {
                    return ("", BadRequest(new ApiErrorDto(
                        "UnsupportedFile", "Upload a PDF, Word document, or plain text file.")));
                }

                try
                {
                    await using var stream = file.OpenReadStream();

                    var extracted = await _textExtraction.ExtractAsync(
                        stream, file.FileName, file.ContentType ?? "application/octet-stream",
                        maxCharacters: ResumeAiService.MaxJobDescriptionCharacters, ct: ct);

                    return extracted.IsEmpty
                        ? ("", StatusCode(422, new ApiErrorDto(
                            "NoTextFound", "No readable text was found in that file.")))
                        : (extracted.Text, null);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not read job description file {Name}", file.FileName);

                    return ("", BadRequest(new ApiErrorDto(
                        "UnreadableFile", "That file could not be read.")));
                }
            }

            if (!string.IsNullOrWhiteSpace(jobUrl))
            {
                var page = await _jobFetcher.FetchAsync(jobUrl, ct);

                return page.Ok
                    ? (page.Text, null)
                    : ("", StatusCode(422, new ApiErrorDto("PageUnreadable", page.Error ?? "That page could not be read.")));
            }

            return ("", BadRequest(new ApiErrorDto(
                "NoPosting", "Paste the job description, upload it, or give a link to it.")));
        }

        [HttpGet]
        public async Task<ActionResult<List<ResumeSummaryDto>>> GetResumes()
        {
            var resumes = await _db.Resumes
                .Where(r => r.UserId == CurrentUserId)
                .OrderByDescending(r => r.LastUpdated)
                .ToListAsync();

            return Ok(resumes.Select(ToSummary).ToList());
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<ResumeDto>> GetResume(int id)
        {
            var resume = await FindAsync(id);
            if (resume is null) return NotFound(NotFoundError());

            return Ok(ToDto(resume));
        }

        [HttpPost]
        public async Task<ActionResult<ResumeDto>> Create(SaveResumeDto dto)
        {
            var resume = new Resume
            {
                UserId = CurrentUserId,
                Title = dto.Title.Trim(),
                Content = JsonSerializer.Serialize(dto.Content),
                CreatedAt = DateTime.UtcNow,
                LastUpdated = DateTime.UtcNow
            };

            _db.Resumes.Add(resume);
            await _db.SaveChangesAsync();

            return CreatedAtAction(nameof(GetResume), new { id = resume.Id }, ToDto(resume));
        }

        /// <summary>
        /// Reads an uploaded resume into editable sections.
        ///
        /// What comes back is a first draft to correct, not a finished record -
        /// a resume laid out in two columns comes out of a PDF interleaved, and
        /// no amount of prompting fixes that reliably. The editor is where it
        /// gets put right.
        /// </summary>
        [EnableRateLimiting("ai")]
        [HttpPost("import")]
        [RequestSizeLimit(MaxUploadBytes)]
        public async Task<ActionResult<ResumeDto>> Import(IFormFile file, CancellationToken ct)
        {
            if (!_resumeAi.IsConfigured)
            {
                return StatusCode(503, new ApiErrorDto(
                    "AiNotConfigured",
                    "AI is not set up on this server, so a file cannot be read in. You can still "
                    + "start a blank resume."));
            }

            if (file is null || file.Length == 0)
            {
                return BadRequest(new ApiErrorDto("NoFile", "No file was uploaded."));
            }

            if (file.Length > MaxUploadBytes)
            {
                return BadRequest(new ApiErrorDto(
                    "FileTooLarge", "That file is larger than 5 MB, which is not a resume."));
            }

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

            if (!AllowedExtensions.Contains(extension))
            {
                return BadRequest(new ApiErrorDto(
                    "UnsupportedFile", "Upload a PDF, Word document, or plain text file."));
            }

            TextExtractionResult extracted;
            try
            {
                await using var stream = file.OpenReadStream();

                extracted = await _textExtraction.ExtractAsync(
                    stream, file.FileName, file.ContentType ?? "application/octet-stream",
                    maxCharacters: ResumeAiService.MaxResumeCharacters, ct: ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not read uploaded resume {Name}", file.FileName);

                return BadRequest(new ApiErrorDto(
                    "UnreadableFile", "That file could not be read. Try exporting it again as a PDF."));
            }

            if (extracted.IsEmpty)
            {
                return StatusCode(422, new ApiErrorDto(
                    "NoTextFound",
                    "No readable text was found. A resume saved as an image, or a scan, has no "
                    + "text layer to read."));
            }

            // Reserved only once the file has been read and has text in it: an
            // unreadable file or a scan costs no credit.
            var credit = await _entitlements.ReserveAsync(CurrentUserId, AiFeature.ResumeAi, ct);
            if (!credit.Granted) return CreditDenied(credit);

            try
            {
                ResumeContentDto content;
                try
                {
                    content = await _resumeAi.ParseAsync(extracted.Text, ct);
                }
                catch (StudyToolException ex)
                {
                    return StatusCode(502, new ApiErrorDto("ImportFailed", ex.Message));
                }
                catch (HttpRequestException ex)
                {
                    _logger.LogWarning(ex, "AI provider call failed during resume import");
                    return StatusCode(502, new ApiErrorDto("AiUnavailable", ex.Message));
                }

                var resume = new Resume
                {
                    UserId = CurrentUserId,
                    Title = Path.GetFileNameWithoutExtension(file.FileName),
                    Content = JsonSerializer.Serialize(content),
                    CreatedAt = DateTime.UtcNow,
                    LastUpdated = DateTime.UtcNow
                };

                _db.Resumes.Add(resume);
                await _db.SaveChangesAsync(ct);
                await _entitlements.CompleteAsync(credit);

                return CreatedAtAction(nameof(GetResume), new { id = resume.Id }, ToDto(resume));
            }
            finally
            {
                // No-op once completed; otherwise the credit goes back.
                await _entitlements.RefundAsync(credit);
            }
        }

        [HttpPut("{id:int}")]
        public async Task<ActionResult<ResumeDto>> Update(int id, SaveResumeDto dto)
        {
            var resume = await FindAsync(id);
            if (resume is null) return NotFound(NotFoundError());

            resume.Title = dto.Title.Trim();
            resume.Content = JsonSerializer.Serialize(dto.Content);
            resume.LastUpdated = DateTime.UtcNow;

            await _db.SaveChangesAsync();

            return Ok(ToDto(resume));
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            var resume = await FindAsync(id);
            if (resume is null) return NotFound(NotFoundError());

            _db.Resumes.Remove(resume);
            await _db.SaveChangesAsync();

            return NoContent();
        }

        /// <summary>
        /// Checks a resume and returns findings. Never edits it.
        ///
        /// Two sources, merged: rules for the checkable facts, and the AI for
        /// whether the writing says anything. The rules run even when the AI is
        /// unavailable or the daily allowance is gone, so this endpoint is
        /// always worth calling.
        /// </summary>
        [EnableRateLimiting("ai")]
        [HttpPost("{id:int}/review")]
        public async Task<ActionResult<ResumeReviewDto>> Review(int id, CancellationToken ct)
        {
            var resume = await FindAsync(id);
            if (resume is null) return NotFound(NotFoundError());

            var content = Deserialise(resume.Content);
            var ruleFindings = ResumeFormatChecker.Check(content);

            var review = new ResumeReviewDto
            {
                Findings = ruleFindings,
                ReviewedAt = DateTime.UtcNow
            };

            if (!_resumeAi.IsConfigured)
            {
                review.Summary = "AI is not set up on this server, so this is the format check only.";
                return Ok(review);
            }

            // Out of credits is not an error here: the format check is free
            // and always useful, so it is still returned, with the reason
            // there is no written review attached for the UI to explain.
            var credit = await _entitlements.ReserveAsync(CurrentUserId, AiFeature.ResumeAi, ct);
            if (!credit.Granted)
            {
                review.CreditLimit = AiLimitErrorDto.From(credit);
                review.Summary = "This is the format check only. " + review.CreditLimit.Message;
                return Ok(review);
            }

            try
            {
                var aiReview = await _resumeAi.ReviewAsync(content, ct);

                review.Summary = aiReview.Summary;
                review.Strengths = aiReview.Strengths;

                // Rule findings first: they are facts, and they are the ones
                // that can be fixed without thinking hard.
                review.Findings = ruleFindings.Concat(aiReview.Findings).ToList();

                await _entitlements.CompleteAsync(credit);
            }
            catch (Exception ex) when (ex is StudyToolException or HttpRequestException)
            {
                _logger.LogWarning(ex, "Resume AI review failed");

                review.Summary =
                    "The written review could not be completed just now, so this is the format "
                    + "check only, and no credit was used. Try again in a minute.";
            }
            finally
            {
                // No-op once completed; otherwise the credit goes back.
                await _entitlements.RefundAsync(credit);
            }

            return Ok(review);
        }

        // ---------- helpers ----------

        private Task<Resume?> FindAsync(int id) =>
            _db.Resumes.FirstOrDefaultAsync(r => r.Id == id && r.UserId == CurrentUserId);

        private static ApiErrorDto NotFoundError() =>
            new("ResumeNotFound", "That resume does not exist, or it does not belong to you.");

        /// <summary>
        /// Reads stored JSON back into sections.
        ///
        /// An empty or unreadable record becomes an empty resume rather than an
        /// error: a resume that will not open is worse than one that opens
        /// blank, because at least a blank one can be retyped.
        /// </summary>
        private static ResumeContentDto Deserialise(string content)
        {
            if (string.IsNullOrWhiteSpace(content)) return new ResumeContentDto();

            try
            {
                return JsonSerializer.Deserialize<ResumeContentDto>(content, Json)
                       ?? new ResumeContentDto();
            }
            catch (JsonException)
            {
                return new ResumeContentDto();
            }
        }

        private static ResumeSummaryDto ToSummary(Resume r)
        {
            var content = Deserialise(r.Content);

            return new ResumeSummaryDto
            {
                Id = r.Id,
                Title = r.Title,
                CreatedAt = r.CreatedAt,
                LastUpdated = r.LastUpdated,
                OwnerName = content.Contact.Name,
                ExperienceCount = content.Experience.Count,
                ProjectCount = content.Projects.Count
            };
        }

        private static ResumeDto ToDto(Resume r)
        {
            var summary = ToSummary(r);

            return new ResumeDto
            {
                Id = summary.Id,
                Title = summary.Title,
                CreatedAt = summary.CreatedAt,
                LastUpdated = summary.LastUpdated,
                OwnerName = summary.OwnerName,
                ExperienceCount = summary.ExperienceCount,
                ProjectCount = summary.ProjectCount,
                Content = Deserialise(r.Content)
            };
        }
    }
}
