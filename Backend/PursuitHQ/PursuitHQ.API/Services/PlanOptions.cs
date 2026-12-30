using PursuitHQ.API.Models;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// The "Plans" configuration section: every AI limit, model and output cap
    /// in one place, so a price or quota change is a config edit (or a Render
    /// env var such as Plans__Limits__StudyChat__ProLimit) rather than a code
    /// change.
    /// </summary>
    public class PlanOptions
    {
        public const string SectionName = "Plans";

        /// <summary>
        /// Turns every AI feature off for everybody, Pro included, so nothing
        /// is spent on Gemini. Nothing is deleted and no credit is taken.
        /// Plans__AiPaused=false on Render turns it back on. See Pausing.md.
        /// </summary>
        public bool AiPaused { get; set; }

        /// <summary>
        /// The most all free users together may spend on AI in one UTC month,
        /// estimated from Gemini's token counts. Past it, free AI pauses until
        /// the 1st. Pro users are never affected. Zero or less turns free AI
        /// off entirely.
        /// </summary>
        public decimal FreeMonthlyBudgetUsd { get; set; } = 15m;

        /// <summary>Written answers graded per test before grading stops.</summary>
        public int MaxGradedSubmissionsPerTest { get; set; } = 2;

        /// <summary>Credits per feature and plan. Keyed by AiFeature name.</summary>
        public Dictionary<string, FeatureLimit> Limits { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Model and output cap per kind of call. Keyed by AiCall name. A
        /// feature can make more than one kind of call (study tools makes
        /// flashcards, tests and grading), and each needs its own cap.
        /// </summary>
        public Dictionary<string, AiCallSettings> Calls { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Price per million tokens, by model id. Used for spend estimates.</summary>
        public Dictionary<string, ModelPrice> Prices { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public FeatureLimit LimitFor(AiFeature feature) =>
            Limits.TryGetValue(feature.ToString(), out var limit)
                ? limit
                : throw new InvalidOperationException(
                    $"No limit is configured for AI feature {feature}. Add Plans:Limits:{feature}.");

        public AiCallSettings CallFor(AiCall call) =>
            Calls.TryGetValue(call.ToString(), out var settings)
                ? settings
                : throw new InvalidOperationException(
                    $"No model settings are configured for AI call {call}. Add Plans:Calls:{call}.");
    }

    public enum LimitPeriod
    {
        /// <summary>Resets on the 1st of each UTC month.</summary>
        Monthly,

        /// <summary>Never resets: a one-time allowance per account.</summary>
        Lifetime
    }

    public class FeatureLimit
    {
        public int FreeLimit { get; set; }
        public LimitPeriod FreePeriod { get; set; } = LimitPeriod.Lifetime;
        public int ProLimit { get; set; }

        /// <summary>Pro is always monthly; kept configurable for symmetry.</summary>
        public LimitPeriod ProPeriod { get; set; } = LimitPeriod.Monthly;
    }

    /// <summary>The kinds of Gemini call the app makes. Each has its own settings.</summary>
    public enum AiCall
    {
        StudyChat,
        StudyChatWithArtifact,
        Flashcards,
        PracticeTest,
        Grading,
        ResumeParse,
        ResumeReview,
        JobMatch,
        SyllabusImport,
        HomeworkHelp
    }

    public class AiCallSettings
    {
        public string Model { get; set; } = "gemini-3.5-flash-lite";

        /// <summary>
        /// Gemini counts thinking tokens against this cap, so it is the visible
        /// answer plus headroom for thinking. Hitting it ends the response as
        /// "incomplete", which is treated as a failure and refunded.
        /// </summary>
        public int MaxOutputTokens { get; set; } = 2000;

        /// <summary>
        /// minimal, low, medium or high. gemini-3.5-flash-lite supports minimal;
        /// gemini-3.8-flash and gemini-4-hydrogen do not, and reject it with an error.
        /// </summary>
        public string ThinkingLevel { get; set; } = "minimal";
    }

    public class ModelPrice
    {
        public decimal InputPerMillionUsd { get; set; }

        /// <summary>Thinking tokens are billed as output.</summary>
        public decimal OutputPerMillionUsd { get; set; }
    }
}
