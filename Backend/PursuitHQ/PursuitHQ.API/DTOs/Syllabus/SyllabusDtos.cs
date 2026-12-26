using System.ComponentModel.DataAnnotations;
using PursuitHQ.API.Models;

namespace PursuitHQ.API.DTOs.Syllabus
{
    /// <summary>
    /// What to read: a file already in the course's materials (uploaded the
    /// usual way, with the usual checks), or pasted text. Exactly one.
    /// </summary>
    public class ExtractSyllabusDto
    {
        public int? SourceMaterialId { get; set; }

        // Matches the most taken from a file (MaxDocumentCharacters): the
        // schedule filter runs on all of it before anything is cut.
        [MaxLength(400_000)]
        public string? Text { get; set; }

        /// <summary>
        /// Skip the schedule filter and read everything. Off by default; the
        /// review page offers it when a schedule-only read missed something.
        /// </summary>
        public bool WholeDocument { get; set; }
    }

    /// <summary>The review table. Nothing in it has been saved.</summary>
    public class SyllabusPreviewDto
    {
        public int CourseId { get; set; }
        public string CourseName { get; set; } = string.Empty;

        /// <summary>The syllabus was longer than what was read; the end may be missing.</summary>
        public bool Truncated { get; set; }

        /// <summary>Only the dated parts were sent to the AI, not the whole syllabus.</summary>
        public bool ScheduleOnly { get; set; }

        public int CharactersRead { get; set; }
        public int CharactersTotal { get; set; }

        public List<SyllabusPreviewItemDto> Items { get; set; } = new();
    }

    public class SyllabusPreviewItemDto
    {
        public string Title { get; set; } = string.Empty;
        public AssignmentType Type { get; set; }

        /// <summary>yyyy-MM-dd, or null when the syllabus gives no usable date.</summary>
        public DateOnly? DueDate { get; set; }

        /// <summary>HH:mm, or null for "due that day".</summary>
        public TimeOnly? DueTime { get; set; }

        public string DateText { get; set; } = string.Empty;
        public string SourceText { get; set; } = string.Empty;
        public List<string> Flags { get; set; } = new();

        /// <summary>An assignment already in this course that looks like the same thing.</summary>
        public int? DuplicateOfId { get; set; }
        public string? DuplicateOfTitle { get; set; }
    }

    public class ConfirmSyllabusDto
    {
        [Required, MinLength(1), MaxLength(200)]
        public List<ConfirmSyllabusItemDto> Items { get; set; } = new();
    }

    public class ConfirmSyllabusItemDto
    {
        [Required, MaxLength(300)]
        public string Title { get; set; } = string.Empty;

        [EnumDataType(typeof(AssignmentType))]
        public AssignmentType Type { get; set; }

        [Required]
        public DateOnly DueDate { get; set; }

        /// <summary>Null for "due that day, no time given".</summary>
        public TimeOnly? DueTime { get; set; }

        [MaxLength(2000)]
        public string? Description { get; set; }
    }

    public class ConfirmSyllabusResultDto
    {
        public int Created { get; set; }

        /// <summary>
        /// Titles saved even though something like them was already there.
        /// The student chose to keep them; this is so the page can say so.
        /// </summary>
        public List<string> LikelyDuplicates { get; set; } = new();
    }
}
