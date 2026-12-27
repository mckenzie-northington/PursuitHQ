namespace PursuitHQ.API.Models
{
    /// <summary>
    /// Which plan a student is on. Stored as an int: do not renumber.
    ///
    /// The plan alone never decides access. EntitlementService combines it
    /// with <see cref="SubscriptionStatus"/> and PlanExpiresAtUtc, so a
    /// Semester Pass past its expiry is treated as Free on every check even
    /// though this column still says SemesterPass.
    /// </summary>
    public enum PlanTier
    {
        Free = 0,
        ProMonthly = 1,
        SemesterPass = 2
    }

    /// <summary>Stored as an int: do not renumber.</summary>
    public enum SubscriptionStatus
    {
        None = 0,
        Active = 1,
        PastDue = 2,
        Canceled = 3,
        Expired = 4
    }

    /// <summary>
    /// Every metered AI feature. Stored as an int in AiUsageCounter: do not
    /// renumber. Adding a feature means adding a limit for it in the "Plans"
    /// configuration section, or EntitlementService refuses it.
    /// </summary>
    public enum AiFeature
    {
        StudyChat = 0,
        StudyTools = 1,
        ResumeAi = 2,
        JobMatch = 3,
        SyllabusImport = 4,
        HomeworkHelp = 5
    }

    /// <summary>
    /// How many credits of one feature a student has used in one period.
    ///
    /// One row per (user, feature, period), enforced by a unique index, and
    /// only ever changed by single atomic statements in EntitlementService -
    /// never read, modified and written back - so two requests at the same
    /// moment cannot both take the last credit.
    ///
    /// The period is a key rather than a date range. Monthly limits use the
    /// UTC month ("2026-12"), so a new month simply has no row yet and starts
    /// at zero with no reset job. One-time starter credits use "lifetime",
    /// which never changes, so they never come back.
    /// </summary>
    public class AiUsageCounter
    {
        public int Id { get; set; }

        public string UserId { get; set; } = string.Empty;
        public ApplicationUser? User { get; set; }

        public AiFeature Feature { get; set; }

        /// <summary>
        /// "lifetime", "to:yyyy-MM-dd" (the end of a Pro credit period) or
        /// "yyyy-MM", in UTC. See EntitlementService.PeriodFor.
        /// </summary>
        public string PeriodKey { get; set; } = string.Empty;

        public int Used { get; set; }

        /// <summary>
        /// UTC, unlike the app's wall-clock DateTimes: this records when a
        /// credit was used, an instant, and the periods it is counted in are
        /// UTC months. Read back with Kind = Unspecified by the app-wide
        /// converter, but the value is UTC.
        /// </summary>
        public DateTime UpdatedAtUtc { get; set; }
    }

    /// <summary>
    /// Estimated Gemini spend for one UTC month, split into free and paid
    /// users. Used to stop free users together spending more than
    /// Plans:FreeMonthlyBudgetUsd, and to see what the AI actually costs.
    ///
    /// Micro-dollars in a long, not a decimal, so the atomic
    /// "add to the total" statement is plain integer arithmetic on every
    /// database. An estimate from Gemini's reported token counts and the
    /// prices in configuration - Google's invoice is the real number.
    /// </summary>
    public class AiSpend
    {
        public int Id { get; set; }

        /// <summary>"yyyy-MM" in UTC.</summary>
        public string PeriodKey { get; set; } = string.Empty;

        public bool IsFreeTier { get; set; }

        public long MicroUsd { get; set; }

        public long Calls { get; set; }

        /// <summary>UTC, for the same reason as AiUsageCounter.UpdatedAtUtc.</summary>
        public DateTime UpdatedAtUtc { get; set; }
    }
}
