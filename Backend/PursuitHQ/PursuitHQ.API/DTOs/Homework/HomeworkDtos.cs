using System.ComponentModel.DataAnnotations;

namespace PursuitHQ.API.DTOs.Homework
{
    /// <summary>A form rather than JSON, because it can carry a photo.</summary>
    public class SolveHomeworkDto
    {
        /// <summary>The problem, or which one in the photo. Optional with a photo.</summary>
        [MaxLength(4000)]
        public string? Text { get; set; }

        public IFormFile? Photo { get; set; }

        public int? CourseId { get; set; }

        /// <summary>Go straight to the full solution instead of the first hint.</summary>
        public bool ShowSolution { get; set; }
    }

    public class HomeworkSummaryDto
    {
        public int Id { get; set; }
        public int? CourseId { get; set; }
        public string? CourseName { get; set; }
        public string ProblemText { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    /// <summary>
    /// A problem and only what the student has asked to see. Anything the
    /// browser receives, they can read - so an unopened solution is not in here.
    /// </summary>
    public class HomeworkDto : HomeworkSummaryDto
    {
        public List<string> Hints { get; set; } = new();
        public int HintsLeft { get; set; }

        /// <summary>Null until asked for.</summary>
        public string? Solution { get; set; }
    }
}
