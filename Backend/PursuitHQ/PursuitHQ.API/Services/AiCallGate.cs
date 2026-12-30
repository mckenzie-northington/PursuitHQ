using PursuitHQ.API.Models;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// One per request. EntitlementService opens it when a credit is reserved;
    /// GeminiAiService refuses to call the model while it is closed, and
    /// reports each call's token usage into it.
    ///
    /// This is what makes "no Gemini call may bypass metering" true at run time
    /// rather than by convention: a new endpoint that forgets to reserve a
    /// credit fails loudly the first time it runs, instead of quietly
    /// spending money nobody is counting.
    /// </summary>
    public class AiCallGate
    {
        private readonly List<AiCallUsage> _calls = new();

        /// <summary>The reservation the current request is spending, if any.</summary>
        public AiReservation? Active { get; private set; }

        public IReadOnlyList<AiCallUsage> Calls => _calls;

        internal void Open(AiReservation reservation) => Active = reservation;

        internal void Close() => Active = null;

        public void EnsureOpen()
        {
            if (Active is null)
            {
                throw new InvalidOperationException(
                    "An AI call was made without a reserved credit. Every Gemini call must go "
                    + "through IEntitlementService.ReserveAsync first.");
            }
        }

        public void Record(AiCallUsage usage) => _calls.Add(usage);

        /// <summary>Usage recorded since the given position, for one reservation's spend.</summary>
        internal IEnumerable<AiCallUsage> CallsSince(int index) => _calls.Skip(index);
    }

    /// <summary>What one model call consumed, as Gemini reported it.</summary>
    public record AiCallUsage(string Model, long InputTokens, long OutputTokens, long ThoughtTokens);

    /// <summary>
    /// A credit held for the duration of one AI operation.
    ///
    /// <see cref="Granted"/> false means the student is out of credits (or free
    /// AI is paused); the rest says why, for the "limit reached" response.
    /// </summary>
    public class AiReservation
    {
        public bool Granted { get; init; }

        public AiFeature Feature { get; init; }

        /// <summary>
        /// "LimitReached", "FreeTierPaused", "EmailNotVerified" or "AiPaused"
        /// when refused.
        /// </summary>
        public string? DeniedReason { get; init; }

        public int Limit { get; init; }

        public int Used { get; init; }

        public LimitPeriod Period { get; init; }

        /// <summary>When the credits come back (UTC). Null for a one-time allowance.</summary>
        public DateTime? ResetsAtUtc { get; init; }

        public bool IsFreeTier { get; init; }

        /// <summary>
        /// False for work included in another credit (grading a test): nothing
        /// was taken from the counter, so nothing is given back on failure.
        /// </summary>
        public bool ConsumedCredit { get; init; }

        internal string UserId { get; init; } = string.Empty;

        internal string PeriodKey { get; init; } = string.Empty;

        internal int CallIndexAtStart { get; init; }

        internal bool Settled { get; set; }
    }
}
