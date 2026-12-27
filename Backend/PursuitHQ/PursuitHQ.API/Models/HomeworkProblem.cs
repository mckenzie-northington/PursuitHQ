namespace PursuitHQ.API.Models
{
    /// <summary>
    /// One homework problem, solved once.
    ///
    /// The hints and the solution are written together, so the hints lead to
    /// the solution actually shown and asking for the next one costs nothing.
    /// How far the student has gone is kept here, and nothing past that point
    /// is sent to the browser.
    ///
    /// A photo is read and then dropped. Only the text of the problem is kept.
    /// </summary>
    public class HomeworkProblem
    {
        public int Id { get; set; }

        public string UserId { get; set; } = string.Empty;
        public ApplicationUser? User { get; set; }

        public int? CourseId { get; set; }
        public Course? Course { get; set; }

        /// <summary>The problem as the AI read it, so a misread photo is easy to spot.</summary>
        public string ProblemText { get; set; } = string.Empty;

        /// <summary>JSON array of strings, gentlest first.</summary>
        public string Hints { get; set; } = "[]";

        public string Solution { get; set; } = string.Empty;

        public int HintsShown { get; set; }
        public bool SolutionShown { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
