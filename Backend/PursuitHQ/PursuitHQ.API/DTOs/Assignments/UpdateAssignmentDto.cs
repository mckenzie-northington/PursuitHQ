using System.ComponentModel.DataAnnotations;
using PursuitHQ.API.Models;

namespace PursuitHQ.API.DTOs.Assignments
{
    public class UpdateAssignmentDto
    {
        [Required, MaxLength(300)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(2000)]
        public string? Description { get; set; }

        [Required]
        public DateTime DueDate { get; set; }

        public AssignmentStatus Status { get; set; }

        [MaxLength(20)]
        public string? Grade { get; set; }

        // Optional, and left unchanged when omitted, so a client that does not
        // know about them cannot reset an imported date-only exam to an
        // assignment due at a specific minute just by editing its title.
        public AssignmentType? Type { get; set; }
        public bool? HasDueTime { get; set; }
    }
}
