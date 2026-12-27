using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;
using PursuitHQ.API.DTOs;
using PursuitHQ.API.DTOs.Homework;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;

namespace PursuitHQ.API.Controllers
{
    /// <summary>
    /// Homework help: a typed or photographed problem, then a hint, another
    /// hint, or the full solution - whichever the student asks for.
    ///
    /// One credit per problem. Everything is written when the problem is sent,
    /// so opening hints and the solution afterwards uses no AI at all.
    /// </summary>
    [Route("api/homework")]
    public class HomeworkController : ApiControllerBase
    {
        /// <summary>The website shrinks photos first; this is for whatever it could not.</summary>
        private const long MaxPhotoBytes = 10 * 1024 * 1024;

        /// <summary>The photo, plus room for the text sent with it.</summary>
        private const long MaxRequestBytes = MaxPhotoBytes + 1024 * 1024;

        private const int MaxListed = 50;
        private const int PreviewLength = 160;

        private readonly ApplicationDbContext _db;
        private readonly IHomeworkAiService _homework;
        private readonly IProfilePhotoService _photos;
        private readonly IEntitlementService _entitlements;
        private readonly ILogger<HomeworkController> _logger;

        public HomeworkController(
            ApplicationDbContext db,
            IHomeworkAiService homework,
            IProfilePhotoService photos,
            IEntitlementService entitlements,
            ILogger<HomeworkController> logger)
        {
            _db = db;
            _homework = homework;
            _photos = photos;
            _entitlements = entitlements;
            _logger = logger;
        }

        /// <summary>The most recent problems, with only the start of each.</summary>
        [HttpGet]
        public async Task<ActionResult<List<HomeworkSummaryDto>>> GetProblems(CancellationToken ct) =>
            Ok(await _db.HomeworkProblems
                .Where(p => p.UserId == CurrentUserId)
                .OrderByDescending(p => p.CreatedAt)
                .ThenByDescending(p => p.Id)
                .Take(MaxListed)
                .Select(p => new HomeworkSummaryDto
                {
                    Id = p.Id,
                    CourseId = p.CourseId,
                    CourseName = p.Course != null ? p.Course.Name : null,
                    ProblemText = p.ProblemText.Length > PreviewLength
                        ? p.ProblemText.Substring(0, PreviewLength)
                        : p.ProblemText,
                    CreatedAt = p.CreatedAt
                })
                .ToListAsync(ct));

        [HttpGet("{id:int}")]
        public async Task<ActionResult<HomeworkDto>> GetProblem(int id, CancellationToken ct)
        {
            var problem = await FindAsync(id, ct);
            return problem is null ? NotFound(ProblemNotFound()) : Ok(ToDto(problem));
        }

        [EnableRateLimiting("ai")]
        [HttpPost("solve")]
        [RequestSizeLimit(MaxRequestBytes)]
        public async Task<ActionResult<HomeworkDto>> Solve(
            [FromForm] SolveHomeworkDto dto, CancellationToken ct)
        {
            if (!_homework.IsConfigured)
            {
                return StatusCode(503, new ApiErrorDto(
                    "AiNotConfigured",
                    "AI is not set up on this server. Set the Ai:ApiKey user secret and restart the API."));
            }

            var hasPhoto = dto.Photo is { Length: > 0 };

            if (!hasPhoto && string.IsNullOrWhiteSpace(dto.Text))
            {
                return BadRequest(new ApiErrorDto(
                    "NoProblem", "Type the problem or add a photo of it."));
            }

            if (hasPhoto && dto.Photo!.Length > MaxPhotoBytes)
            {
                return BadRequest(new ApiErrorDto(
                    "FileTooLarge", "That photo is over 10MB. Try a smaller one."));
            }

            Course? course = null;
            if (dto.CourseId is int courseId)
            {
                course = await _db.Courses.FirstOrDefaultAsync(
                    c => c.Id == courseId && c.UserId == CurrentUserId, ct);

                if (course is null)
                {
                    return NotFound(new ApiErrorDto(
                        "CourseNotFound", "That course does not exist, or it does not belong to you."));
                }
            }

            AiImage? photo = null;
            if (hasPhoto)
            {
                try
                {
                    await using var upload = dto.Photo!.OpenReadStream();
                    var encoded = await _photos.EncodeAsync(upload, ct);
                    photo = new AiImage(encoded.Bytes, encoded.ContentType);
                }
                catch (InvalidImageException ex)
                {
                    return BadRequest(new ApiErrorDto("InvalidImage", ex.Message));
                }
            }

            // Reserved after every check that needs no AI. Given back in the
            // finally unless the problem is saved, an unreadable photo included.
            var credit = await _entitlements.ReserveAsync(CurrentUserId, AiFeature.HomeworkHelp, ct);
            if (!credit.Granted) return CreditDenied(credit);

            try
            {
                SolvedProblem solved;
                try
                {
                    solved = await _homework.SolveAsync(dto.Text, photo, course?.Name, ct);
                }
                catch (StudyToolException ex)
                {
                    return StatusCode(422, new ApiErrorDto("CouldNotSolve", ex.Message));
                }
                catch (AiIncompleteException)
                {
                    return StatusCode(422, new ApiErrorDto(
                        "CouldNotSolve",
                        "That problem was too long to finish in one go. Try sending one part at a "
                        + "time. No credit was used."));
                }
                catch (HttpRequestException ex)
                {
                    _logger.LogWarning(ex, "AI provider call failed");
                    return StatusCode(502, new ApiErrorDto("AiUnavailable", ex.Message));
                }

                var problem = new HomeworkProblem
                {
                    UserId = CurrentUserId,
                    CourseId = course?.Id,
                    Course = course,
                    ProblemText = solved.Problem,
                    Hints = JsonSerializer.Serialize(solved.Hints),
                    Solution = solved.Solution,
                    HintsShown = dto.ShowSolution ? 0 : 1,
                    SolutionShown = dto.ShowSolution,
                    CreatedAt = DateTime.UtcNow
                };

                _db.HomeworkProblems.Add(problem);
                await _db.SaveChangesAsync(ct);
                await _entitlements.CompleteAsync(credit);

                return CreatedAtAction(nameof(GetProblem), new { id = problem.Id }, ToDto(problem));
            }
            finally
            {
                // No-op once completed; otherwise the credit goes back.
                await _entitlements.RefundAsync(credit);
            }
        }

        /// <summary>Opens the next hint. Harmless when there are none left.</summary>
        [HttpPost("{id:int}/hint")]
        public async Task<ActionResult<HomeworkDto>> NextHint(int id, CancellationToken ct)
        {
            var problem = await FindAsync(id, ct);
            if (problem is null) return NotFound(ProblemNotFound());

            problem.HintsShown = Math.Min(problem.HintsShown + 1, ReadHints(problem).Count);
            await _db.SaveChangesAsync(ct);

            return Ok(ToDto(problem));
        }

        [HttpPost("{id:int}/solution")]
        public async Task<ActionResult<HomeworkDto>> ShowSolution(int id, CancellationToken ct)
        {
            var problem = await FindAsync(id, ct);
            if (problem is null) return NotFound(ProblemNotFound());

            problem.SolutionShown = true;
            await _db.SaveChangesAsync(ct);

            return Ok(ToDto(problem));
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id, CancellationToken ct)
        {
            var problem = await FindAsync(id, ct);
            if (problem is null) return NotFound(ProblemNotFound());

            _db.HomeworkProblems.Remove(problem);
            await _db.SaveChangesAsync(ct);

            return NoContent();
        }

        // ---------- helpers ----------

        private Task<HomeworkProblem?> FindAsync(int id, CancellationToken ct) =>
            _db.HomeworkProblems
                .Include(p => p.Course)
                .FirstOrDefaultAsync(p => p.Id == id && p.UserId == CurrentUserId, ct);

        private static List<string> ReadHints(HomeworkProblem problem) =>
            JsonSerializer.Deserialize<List<string>>(problem.Hints) ?? new List<string>();

        private static HomeworkDto ToDto(HomeworkProblem p)
        {
            var hints = ReadHints(p);

            return new HomeworkDto
            {
                Id = p.Id,
                CourseId = p.CourseId,
                CourseName = p.Course?.Name,
                ProblemText = p.ProblemText,
                CreatedAt = p.CreatedAt,
                Hints = hints.Take(p.HintsShown).ToList(),
                HintsLeft = Math.Max(0, hints.Count - p.HintsShown),
                Solution = p.SolutionShown ? p.Solution : null
            };
        }

        private static ApiErrorDto ProblemNotFound() =>
            new("ProblemNotFound", "That problem does not exist, or it does not belong to you.");
    }
}
