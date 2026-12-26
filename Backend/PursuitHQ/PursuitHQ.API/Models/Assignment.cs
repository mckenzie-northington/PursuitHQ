namespace PursuitHQ.API.Models
{
    /// <summary>A piece of work due for a course.</summary>
    public class Assignment
    {
        public int Id { get; set; }

        public int CourseId { get; set; }
        public Course? Course { get; set; }

        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }

        public DateTime DueDate { get; set; }

        /// <summary>
        /// False when the work is due on a day but at no stated time - most
        /// syllabus entries ("Essay 2 due Oct 14"). DueDate then holds 23:59
        /// that day, so it sorts, reminds and turns overdue at the end of the
        /// day rather than at midnight the morning of, and the UI shows the
        /// date alone instead of an invented time. Existing rows were all
        /// entered with a time, so the default is true.
        /// </summary>
        public bool HasDueTime { get; set; } = true;

        public AssignmentType Type { get; set; } = AssignmentType.Assignment;

        public AssignmentStatus Status { get; set; } = AssignmentStatus.NotStarted;

        /// <summary>Recorded after grading, e.g. "94" or "A-". Free text on purpose.</summary>
        public string? Grade { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
