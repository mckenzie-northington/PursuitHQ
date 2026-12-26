namespace PursuitHQ.API.Models
{
    /// <summary>A practice quiz, usually generated from uploaded material.</summary>
    public class Quiz
    {
        public int Id { get; set; }

        public string UserId { get; set; } = string.Empty;
        public ApplicationUser? User { get; set; }

        public int? CourseId { get; set; }
        public Course? Course { get; set; }

        public int? SourceMaterialId { get; set; }
        public StudyMaterial? SourceMaterial { get; set; }

        public int? SourceNoteId { get; set; }
        public Note? SourceNote { get; set; }

        public string Title { get; set; } = string.Empty;
        public bool IsAiGenerated { get; set; }

        /// <summary>
        /// How many submissions of this test have had their written answers
        /// graded by the AI. Grading is included in the test's credit rather
        /// than costing one of its own, so this is what keeps it bounded:
        /// past Plans:MaxGradedSubmissionsPerTest, written answers are shown
        /// against the key instead. Changed only by atomic statements.
        /// </summary>
        public int GradedSubmissionCount { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<QuizQuestion> Questions { get; set; } = new List<QuizQuestion>();
        public ICollection<QuizAttempt> Attempts { get; set; } = new List<QuizAttempt>();
    }
}
