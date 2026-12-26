using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;
using PursuitHQ.API.DTOs;
using PursuitHQ.API.DTOs.Assignments;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;

namespace PursuitHQ.API.Controllers
{
    [Route("api/[controller]")]
    public class AssignmentsController : ApiControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly ICreationNotifier _notifier;
        private readonly IUserClock _clock;

        public AssignmentsController(
            ApplicationDbContext db, ICreationNotifier notifier, IUserClock clock)
        {
            _db = db;
            _notifier = notifier;
            _clock = clock;
        }

        /// <summary>
        /// Assignments across all of the student's courses, with filters.
        /// </summary>
        [HttpGet]
        public async Task<ActionResult<List<AssignmentDto>>> GetAssignments(
            [FromQuery] int? courseId,
            [FromQuery] AssignmentStatus? status,
            [FromQuery] DateTime? dueBefore,
            [FromQuery] DateTime? dueAfter)
        {
            // Assignment has no UserId of its own - it belongs to a Course,
            // which belongs to a user. So ownership is enforced through the
            // course relationship.
            var query = _db.Assignments
                .Where(a => a.Course!.UserId == CurrentUserId);

            if (courseId.HasValue) query = query.Where(a => a.CourseId == courseId.Value);
            if (status.HasValue) query = query.Where(a => a.Status == status.Value);
            if (dueBefore.HasValue) query = query.Where(a => a.DueDate <= dueBefore.Value);
            if (dueAfter.HasValue) query = query.Where(a => a.DueDate >= dueAfter.Value);

            // Due dates are wall-clock, so "overdue" is a wall-clock question,
            // and the wall clock that matters is the student's. See IUserClock.
            var now = await _clock.LocalNowAsync(CurrentUserId);

            var assignments = await query
                .OrderBy(a => a.DueDate)
                .Select(a => new AssignmentDto
                {
                    Id = a.Id,
                    CourseId = a.CourseId,
                    CourseName = a.Course!.Name,
                    Title = a.Title,
                    Description = a.Description,
                    DueDate = a.DueDate,
                    HasDueTime = a.HasDueTime,
                    Type = a.Type,
                    Status = a.Status,
                    Grade = a.Grade,
                    CreatedAt = a.CreatedAt,
                    IsOverdue = a.DueDate < now && a.Status != AssignmentStatus.Completed
                })
                .ToListAsync();

            return Ok(assignments);
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<AssignmentDto>> GetAssignment(int id)
        {
            var assignment = await _db.Assignments
                .Include(a => a.Course)
                .FirstOrDefaultAsync(a => a.Id == id && a.Course!.UserId == CurrentUserId);

            if (assignment is null) return NotFound(NotFoundError());

            return Ok(ToDto(assignment, await _clock.LocalNowAsync(CurrentUserId)));
        }

        [HttpPost]
        public async Task<ActionResult<AssignmentDto>> CreateAssignment(CreateAssignmentDto dto)
        {
            // Confirm the student owns the course they are adding this to.
            var course = await _db.Courses
                .FirstOrDefaultAsync(c => c.Id == dto.CourseId && c.UserId == CurrentUserId);

            if (course is null)
            {
                return NotFound(new ApiErrorDto(
                    "CourseNotFound", "That course does not exist, or it does not belong to you."));
            }

            var assignment = new Assignment
            {
                CourseId = dto.CourseId,
                Title = dto.Title,
                Description = dto.Description,
                DueDate = dto.HasDueTime ? dto.DueDate : EndOfDay(dto.DueDate),
                HasDueTime = dto.HasDueTime,
                Type = dto.Type,
                Status = dto.Status,
                CreatedAt = DateTime.UtcNow
            };

            _db.Assignments.Add(assignment);
            await _db.SaveChangesAsync();

            assignment.Course = course;

            await _notifier.ItemCreatedAsync(
                CurrentUserId, "assignment", assignment.Title,
                assignment.HasDueTime
                    ? $"{course.Name} - due {assignment.DueDate:dddd, d MMMM} at {assignment.DueDate:h:mm tt}"
                    : $"{course.Name} - due {assignment.DueDate:dddd, d MMMM}");

            return CreatedAtAction(
                nameof(GetAssignment),
                new { id = assignment.Id },
                ToDto(assignment, await _clock.LocalNowAsync(CurrentUserId)));
        }

        [HttpPut("{id:int}")]
        public async Task<ActionResult<AssignmentDto>> UpdateAssignment(int id, UpdateAssignmentDto dto)
        {
            var assignment = await _db.Assignments
                .Include(a => a.Course)
                .FirstOrDefaultAsync(a => a.Id == id && a.Course!.UserId == CurrentUserId);

            if (assignment is null) return NotFound(NotFoundError());

            if (dto.Type is AssignmentType type) assignment.Type = type;
            if (dto.HasDueTime is bool hasTime) assignment.HasDueTime = hasTime;

            assignment.Title = dto.Title;
            assignment.Description = dto.Description;
            assignment.DueDate = assignment.HasDueTime ? dto.DueDate : EndOfDay(dto.DueDate);
            assignment.Status = dto.Status;
            assignment.Grade = dto.Grade;

            await _db.SaveChangesAsync();

            return Ok(ToDto(assignment, await _clock.LocalNowAsync(CurrentUserId)));
        }

        /// <summary>
        /// Flips just the status - what the calendar checkbox calls.
        /// </summary>
        [HttpPatch("{id:int}/status")]
        public async Task<ActionResult<AssignmentDto>> UpdateStatus(
            int id, UpdateAssignmentStatusDto dto)
        {
            var assignment = await _db.Assignments
                .Include(a => a.Course)
                .FirstOrDefaultAsync(a => a.Id == id && a.Course!.UserId == CurrentUserId);

            if (assignment is null) return NotFound(NotFoundError());

            assignment.Status = dto.Status;
            await _db.SaveChangesAsync();

            return Ok(ToDto(assignment, await _clock.LocalNowAsync(CurrentUserId)));
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeleteAssignment(int id)
        {
            var assignment = await _db.Assignments
                .Include(a => a.Course)
                .FirstOrDefaultAsync(a => a.Id == id && a.Course!.UserId == CurrentUserId);

            if (assignment is null) return NotFound(NotFoundError());

            _db.Assignments.Remove(assignment);
            await _db.SaveChangesAsync();

            return NoContent();
        }

        // ---------- helpers ----------

        private static ApiErrorDto NotFoundError() =>
            new("AssignmentNotFound", "That assignment does not exist, or it does not belong to you.");

        /// <summary>
        /// Takes "now" rather than reading a clock, so that every caller has to
        /// decide whose clock it is. That decision being invisible is what made
        /// this wrong in the first place.
        /// </summary>
        /// <summary>
        /// 23:59 on the given day: where a date-only deadline is stored. See
        /// Assignment.HasDueTime. Wall-clock, like every due date.
        /// </summary>
        public static DateTime EndOfDay(DateTime date) =>
            DateTime.SpecifyKind(date.Date.AddHours(23).AddMinutes(59), DateTimeKind.Unspecified);

        private static AssignmentDto ToDto(Assignment a, DateTime now) => new()
        {
            Id = a.Id,
            CourseId = a.CourseId,
            CourseName = a.Course?.Name ?? string.Empty,
            Title = a.Title,
            Description = a.Description,
            DueDate = a.DueDate,
            HasDueTime = a.HasDueTime,
            Type = a.Type,
            Status = a.Status,
            Grade = a.Grade,
            CreatedAt = a.CreatedAt,
            IsOverdue = a.DueDate < now && a.Status != AssignmentStatus.Completed
        };
    }
}
