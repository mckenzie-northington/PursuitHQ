using System.ComponentModel.DataAnnotations;

namespace PursuitHQ.API.DTOs.Homework
{
    /// <summary>A form rather than JSON, because it can carry a file.</summary>
    public class SolveHomeworkDto
    {
        /// <summary>The problem, or which one in the file. Optional with a file.</summary>
        [MaxLength(4000)]
        public string? Text { get; set; }

        /// <summary>A photo or a PDF.</summary>
        public IFormFile? File { get; set; }

        public int? CourseId { get; set; }

        /// <summary>Go straight to the full solution instead of the first hint.</summary>
        public bool ShowSolution { get; set; }
    }

    /// <summary>
    /// A link for sending photos from a phone. <see cref="Code"/> goes in the
    /// QR code and is what lets the phone send; <see cref="Id"/> is how the
    /// signed-in page asks whether a photo has arrived.
    /// </summary>
    public record PhoneLinkDto(string Id, string Code, int ExpiresInSeconds);

    public class PhoneCodeDto
    {
        [Required, MaxLength(100)]
        public string Code { get; set; } = string.Empty;
    }

    public class PhonePhotoDto
    {
        [Required, MaxLength(100)]
        public string Code { get; set; } = string.Empty;

        public IFormFile? Photo { get; set; }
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
