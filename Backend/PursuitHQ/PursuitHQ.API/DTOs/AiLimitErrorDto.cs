using System.Globalization;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;

namespace PursuitHQ.API.DTOs
{
    /// <summary>
    /// The one "you can't use this AI feature right now" response, the same
    /// shape from every endpoint so the frontend handles it in one place.
    ///
    /// Status codes:
    ///   402 LimitReached     - out of credits for this feature
    ///   402 FreeTierPaused   - free AI is paused for the month (budget cap)
    ///   403 EmailNotVerified - credits need a verified email
    ///   503 AiPaused         - AI is switched off for everybody
    /// 429 stays what it already was: the per-minute burst limiter.
    /// </summary>
    public class AiLimitErrorDto : ApiErrorDto
    {
        /// <summary>AiFeature name, e.g. "StudyChat".</summary>
        public string Feature { get; set; } = string.Empty;

        public int Limit { get; set; }

        public int Used { get; set; }

        /// <summary>"Monthly" or "Lifetime".</summary>
        public string Period { get; set; } = string.Empty;

        /// <summary>When credits come back, UTC with a "Z". Null for one-time credits, or when Pro ends first.</summary>
        public DateTime? ResetsAtUtc { get; set; }

        public bool IsFreeTier { get; set; }

        public static int StatusFor(AiReservation r) =>
            r.DeniedReason switch
            {
                "EmailNotVerified" => 403,
                "AiPaused" => 503,
                _ => 402
            };

        public static AiLimitErrorDto From(AiReservation r)
        {
            var label = Label(r.Feature);
            var resets = r.ResetsAtUtc is { } at
                ? at.ToString("MMMM d", CultureInfo.InvariantCulture)
                : null;

            var message = r.DeniedReason switch
            {
                "EmailNotVerified" =>
                    "Verify your email address to use the AI features. Check your inbox for the "
                    + "link, or send a new one from Settings.",

                "AiPaused" =>
                    "AI features are paused for now and will be back later. Everything you have "
                    + "already made is still here, and the rest of PursuitHQ works as usual.",

                "FreeTierPaused" =>
                    "Free AI is paused for the rest of this month because a lot of students have "
                    + $"been using it. It comes back on {resets}. Student Pro is not affected.",

                _ when r.Period == LimitPeriod.Lifetime =>
                    $"You have used your {r.Limit} free {label}. Upgrade to Student Pro for more "
                    + "every month.",

                _ when r.IsFreeTier =>
                    $"You have used all {r.Limit} free {label} for this month. They reset on "
                    + $"{resets}, or upgrade to Student Pro for more.",

                _ when resets is null =>
                    $"You have used all {r.Limit} {label}, and your Student Pro ends before they refill.",

                _ =>
                    $"You have used all {r.Limit} {label} for this month. They refill on {resets}."
            };

            return new AiLimitErrorDto
            {
                Error = r.DeniedReason ?? "LimitReached",
                Message = message,
                Feature = r.Feature.ToString(),
                Limit = r.Limit,
                Used = r.Used,
                Period = r.Period.ToString(),
                // Utc kind so the JSON carries a "Z": this is an instant, not
                // a wall-clock time, unlike the app's other DateTimes.
                ResetsAtUtc = r.ResetsAtUtc is { } u ? DateTime.SpecifyKind(u, DateTimeKind.Utc) : null,
                IsFreeTier = r.IsFreeTier
            };
        }

        public static string Label(AiFeature feature) => feature switch
        {
            AiFeature.StudyChat => "AI study messages",
            AiFeature.StudyTools => "study tool credits",
            AiFeature.ResumeAi => "resume AI credits",
            AiFeature.JobMatch => "job matches",
            AiFeature.SyllabusImport => "syllabus imports",
            AiFeature.HomeworkHelp => "homework problems",
            _ => "AI credits"
        };
    }
}
