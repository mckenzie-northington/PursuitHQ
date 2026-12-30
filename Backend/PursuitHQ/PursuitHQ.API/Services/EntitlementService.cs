using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PursuitHQ.API.Data;
using PursuitHQ.API.Models;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// The one place that decides what a student's plan is and how much AI
    /// they have left.
    ///
    /// The pattern every AI endpoint follows:
    ///
    ///   var credit = await entitlements.ReserveAsync(userId, feature, ct);
    ///   if (!credit.Granted) return the limit-reached error;
    ///   try   { call the AI; await entitlements.CompleteAsync(credit); }
    ///   catch { await entitlements.RefundAsync(credit); ... }
    ///
    /// The credit is taken *before* the call, atomically, so twenty requests
    /// sent at once cannot all see "one left" and all go through. It is given
    /// back if the call fails, so a student is only ever charged for an
    /// answer they actually got.
    /// </summary>
    public interface IEntitlementService
    {
        /// <summary>The student's effective plan right now. An expired pass is Free.</summary>
        Task<PlanSnapshot> GetPlanAsync(string userId, CancellationToken ct = default);

        /// <summary>Credits used and remaining for every feature, for the UI.</summary>
        Task<UsageSummary> GetUsageAsync(string userId, CancellationToken ct = default);

        /// <summary>Whether at least one credit of this feature is left. Takes nothing.</summary>
        Task<bool> HasCreditAsync(string userId, AiFeature feature, CancellationToken ct = default);

        /// <summary>Takes one credit atomically, or says why it cannot.</summary>
        Task<AiReservation> ReserveAsync(string userId, AiFeature feature, CancellationToken ct = default);

        /// <summary>
        /// Opens the AI gate for work already paid for by another credit
        /// (grading a test the student generated). Takes no credit, but still
        /// needs a verified email, still respects the free-tier budget, and
        /// still records what it spent.
        /// </summary>
        Task<AiReservation> ReserveIncludedAsync(string userId, AiFeature feature, CancellationToken ct = default);

        /// <summary>The AI work succeeded: keep the credit and record the spend.</summary>
        Task CompleteAsync(AiReservation reservation);

        /// <summary>
        /// The AI work failed: give the credit back. What Google billed for the
        /// failed call is still recorded, because it was still spent.
        /// </summary>
        Task RefundAsync(AiReservation reservation);
    }

    public record PlanSnapshot(
        PlanTier Tier,
        SubscriptionStatus Status,
        bool IsPro,
        DateTime? PlanExpiresAtUtc,
        bool EmailVerified,
        bool CancelAtPeriodEnd = false);

    public record FeatureUsage(
        AiFeature Feature,
        int Limit,
        int Used,
        int Remaining,
        LimitPeriod Period,
        DateTime? ResetsAtUtc);

    public record UsageSummary(
        PlanSnapshot Plan,
        bool FreeTierPaused,
        IReadOnlyList<FeatureUsage> Features);

    public class EntitlementService : IEntitlementService
    {
        public const string LifetimePeriodKey = "lifetime";

        private readonly ApplicationDbContext _db;
        private readonly PlanOptions _plans;
        private readonly AiCallGate _gate;
        private readonly TimeProvider _time;
        private readonly ILogger<EntitlementService> _logger;

        public EntitlementService(
            ApplicationDbContext db,
            IOptions<PlanOptions> plans,
            AiCallGate gate,
            TimeProvider time,
            ILogger<EntitlementService> logger)
        {
            _db = db;
            _plans = plans.Value;
            _gate = gate;
            _time = time;
            _logger = logger;
        }

        private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

        // ---------- plan ----------

        /// <summary>
        /// Whether a stored plan grants Pro at this instant.
        ///
        /// Static and pure so it can be tested without a database. The rules:
        ///   Free, or status None/Expired         - not Pro.
        ///   Past due                             - Pro: access is kept while
        ///                                          Stripe retries the card.
        ///   Active or Canceled with an expiry    - Pro until the expiry. A
        ///                                          canceled plan keeps what was
        ///                                          paid for.
        ///   Monthly, Active, no expiry recorded  - Pro (the webhook has not
        ///                                          written the period yet).
        ///   Semester Pass with no expiry         - not Pro. A pass is defined by
        ///                                          its end date.
        /// </summary>
        public static bool IsPro(PlanTier tier, SubscriptionStatus status, DateTime? expiresAtUtc, DateTime nowUtc)
        {
            if (tier == PlanTier.Free) return false;
            if (status is SubscriptionStatus.None or SubscriptionStatus.Expired) return false;

            if (tier == PlanTier.ProMonthly && status == SubscriptionStatus.PastDue) return true;

            if (expiresAtUtc is null)
            {
                return tier == PlanTier.ProMonthly && status == SubscriptionStatus.Active;
            }

            // Stored as UTC, handed back with Kind = Unspecified by the
            // app-wide converter. Compare the ticks as UTC.
            var expiry = DateTime.SpecifyKind(expiresAtUtc.Value, DateTimeKind.Utc);
            return expiry > nowUtc;
        }

        public async Task<PlanSnapshot> GetPlanAsync(string userId, CancellationToken ct = default)
        {
            var user = await _db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new
                {
                    u.PlanTier,
                    u.SubscriptionStatus,
                    u.PlanExpiresAtUtc,
                    u.PlanCancelAtPeriodEnd,
                    u.EmailConfirmed
                })
                .FirstOrDefaultAsync(ct);

            if (user is null)
            {
                return new PlanSnapshot(PlanTier.Free, SubscriptionStatus.None, false, null, false);
            }

            var isPro = IsPro(user.PlanTier, user.SubscriptionStatus, user.PlanExpiresAtUtc, UtcNow);

            return new PlanSnapshot(
                isPro ? user.PlanTier : PlanTier.Free,
                user.SubscriptionStatus,
                isPro,
                user.PlanExpiresAtUtc,
                user.EmailConfirmed,
                user.PlanCancelAtPeriodEnd);
        }

        // ---------- periods ----------

        private (int Limit, LimitPeriod Period) LimitFor(AiFeature feature, bool isPro)
        {
            var limit = _plans.LimitFor(feature);
            return isPro ? (limit.ProLimit, limit.ProPeriod) : (limit.FreeLimit, limit.FreePeriod);
        }

        /// <summary>A Semester Pass refills this often, so 120 days is exactly four sets.</summary>
        public const int PassRefillDays = 30;

        /// <summary>
        /// The counter a credit comes out of now, and when the next full set
        /// arrives (null if none will).
        ///
        /// Pro credits follow the days paid for, not the calendar: a set that
        /// refilled on the 1st would give a pass bought mid-month five sets
        /// instead of four, and a new subscriber two for one payment.
        ///   Semester Pass  - every 30 days, counted back from its end. A second
        ///                    pass or a refund moves the end by whole blocks (as
        ///                    long as SemesterPassDays is a multiple of 30), so
        ///                    the current block keeps its counter.
        ///   Monthly        - when Stripe renews it, which moves the expiry.
        ///   Anything else  - the calendar month, in UTC.
        /// </summary>
        public static (string Key, DateTime? ResetsAtUtc) PeriodFor(
            LimitPeriod period, PlanSnapshot plan, DateTime nowUtc)
        {
            if (period == LimitPeriod.Lifetime) return (LifetimePeriodKey, null);

            if (!plan.IsPro || plan.PlanExpiresAtUtc is not { } stored)
            {
                return (MonthKey(nowUtc), NextMonth(nowUtc));
            }

            var planEnd = DateTime.SpecifyKind(stored, DateTimeKind.Utc);

            if (plan.Tier != PlanTier.SemesterPass)
            {
                var renews = plan.Status == SubscriptionStatus.Active && !plan.CancelAtPeriodEnd;
                return (KeyEnding(planEnd), renews ? planEnd : null);
            }

            var block = TimeSpan.FromDays(PassRefillDays);
            var blocksAfterThis = (planEnd - nowUtc).Ticks / block.Ticks;

            // Exactly on a boundary, the new block has begun.
            if ((planEnd - nowUtc).Ticks % block.Ticks == 0) blocksAfterThis--;

            var blockEnd = planEnd - blocksAfterThis * block;
            return (KeyEnding(blockEnd), blocksAfterThis > 0 ? blockEnd : null);
        }

        private static string KeyEnding(DateTime endUtc) =>
            "to:" + endUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static string MonthKey(DateTime nowUtc) =>
            nowUtc.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        private static DateTime NextMonth(DateTime nowUtc) =>
            new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);

        // ---------- usage ----------

        public async Task<UsageSummary> GetUsageAsync(string userId, CancellationToken ct = default)
        {
            var plan = await GetPlanAsync(userId, ct);
            var now = UtcNow;

            var counters = await _db.AiUsageCounters
                .AsNoTracking()
                .Where(c => c.UserId == userId)
                .Select(c => new { c.Feature, c.PeriodKey, c.Used })
                .ToListAsync(ct);

            var features = new List<FeatureUsage>();

            foreach (var feature in Enum.GetValues<AiFeature>())
            {
                var (limit, period) = LimitFor(feature, plan.IsPro);
                var (key, resets) = PeriodFor(period, plan, now);
                var used = counters.FirstOrDefault(c => c.Feature == feature && c.PeriodKey == key)?.Used ?? 0;

                features.Add(new FeatureUsage(
                    feature, limit, used, Math.Max(0, limit - used), period, resets));
            }

            var paused = !plan.IsPro && await FreeBudgetExhaustedAsync(now, ct);

            return new UsageSummary(plan, paused, features);
        }

        public async Task<bool> HasCreditAsync(string userId, AiFeature feature, CancellationToken ct = default)
        {
            if (_plans.AiPaused) return false;

            var plan = await GetPlanAsync(userId, ct);
            if (!plan.EmailVerified) return false;

            var now = UtcNow;
            if (!plan.IsPro && await FreeBudgetExhaustedAsync(now, ct)) return false;

            var (limit, period) = LimitFor(feature, plan.IsPro);
            var (key, _) = PeriodFor(period, plan, now);

            var used = await _db.AiUsageCounters
                .Where(c => c.UserId == userId && c.Feature == feature && c.PeriodKey == key)
                .Select(c => (int?)c.Used)
                .FirstOrDefaultAsync(ct) ?? 0;

            return used < limit;
        }

        // ---------- reserve ----------

        public Task<AiReservation> ReserveAsync(string userId, AiFeature feature, CancellationToken ct = default) =>
            ReserveCoreAsync(userId, feature, consume: true, ct);

        public Task<AiReservation> ReserveIncludedAsync(string userId, AiFeature feature, CancellationToken ct = default) =>
            ReserveCoreAsync(userId, feature, consume: false, ct);

        private async Task<AiReservation> ReserveCoreAsync(
            string userId, AiFeature feature, bool consume, CancellationToken ct)
        {
            var plan = await GetPlanAsync(userId, ct);
            var now = UtcNow;
            var (limit, period) = LimitFor(feature, plan.IsPro);
            var (key, resets) = PeriodFor(period, plan, now);

            AiReservation Denied(string reason, int used) => new()
            {
                Granted = false,
                Feature = feature,
                DeniedReason = reason,
                Limit = limit,
                Used = used,
                Period = period,
                ResetsAtUtc = reason == "FreeTierPaused" ? NextMonth(now) : resets,
                IsFreeTier = !plan.IsPro
            };

            // First: verifying an email would not help.
            if (_plans.AiPaused) return Denied("AiPaused", 0);

            if (!plan.EmailVerified) return Denied("EmailNotVerified", 0);

            if (!plan.IsPro && await FreeBudgetExhaustedAsync(now, ct))
            {
                return Denied("FreeTierPaused", 0);
            }

            var used = 0;

            if (consume)
            {
                if (limit <= 0) return Denied("LimitReached", 0);

                // One statement, so it is atomic on its own: create the row at
                // 1, or add 1 to it - but only while it is below the limit. If
                // the limit is already reached the WHERE stops the update, no
                // row comes back, and the credit is refused. Two requests
                // racing for the last credit are serialized by the row lock;
                // the second one finds the limit reached.
                //
                // Raw SQL because EF has no upsert. Plain ANSI quoting and
                // ON CONFLICT ... RETURNING work on both PostgreSQL and SQLite,
                // so the tests exercise this exact statement.
                var rows = await _db.Database.SqlQuery<int>($"""
                    INSERT INTO "AiUsageCounters" ("UserId", "Feature", "PeriodKey", "Used", "UpdatedAtUtc")
                    VALUES ({userId}, {(int)feature}, {key}, 1, {now})
                    ON CONFLICT ("UserId", "Feature", "PeriodKey")
                    DO UPDATE SET "Used" = "AiUsageCounters"."Used" + 1, "UpdatedAtUtc" = excluded."UpdatedAtUtc"
                    WHERE "AiUsageCounters"."Used" < {limit}
                    RETURNING "Used" AS "Value"
                    """).ToListAsync(ct);

                if (rows.Count == 0) return Denied("LimitReached", limit);

                used = rows[0];
            }

            var reservation = new AiReservation
            {
                Granted = true,
                Feature = feature,
                Limit = limit,
                Used = used,
                Period = period,
                ResetsAtUtc = resets,
                IsFreeTier = !plan.IsPro,
                ConsumedCredit = consume,
                UserId = userId,
                PeriodKey = key,
                CallIndexAtStart = _gate.Calls.Count
            };

            _gate.Open(reservation);
            return reservation;
        }

        // ---------- settle ----------

        public async Task CompleteAsync(AiReservation reservation)
        {
            if (!reservation.Granted || reservation.Settled) return;
            reservation.Settled = true;

            await RecordSpendAsync(reservation);
            _gate.Close();
        }

        public async Task RefundAsync(AiReservation reservation)
        {
            if (!reservation.Granted || reservation.Settled) return;
            reservation.Settled = true;

            if (reservation.ConsumedCredit)
            {
                // CancellationToken.None on purpose: a student closing the tab
                // mid-request must still get their credit back.
                await _db.AiUsageCounters
                    .Where(c => c.UserId == reservation.UserId
                                && c.Feature == reservation.Feature
                                && c.PeriodKey == reservation.PeriodKey
                                && c.Used > 0)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(c => c.Used, c => c.Used - 1)
                        .SetProperty(c => c.UpdatedAtUtc, UtcNow), CancellationToken.None);
            }

            await RecordSpendAsync(reservation);
            _gate.Close();
        }

        // ---------- spend ----------

        private async Task<bool> FreeBudgetExhaustedAsync(DateTime now, CancellationToken ct)
        {
            if (_plans.FreeMonthlyBudgetUsd <= 0) return true;

            var key = MonthKey(now);
            var spent = await _db.AiSpends
                .Where(s => s.PeriodKey == key && s.IsFreeTier)
                .Select(s => (long?)s.MicroUsd)
                .FirstOrDefaultAsync(ct) ?? 0;

            // Checked before the call, not after, so a handful of requests
            // already in flight when the budget runs out can overshoot it by a
            // few cents. That is the trade for not holding a lock across a
            // ten-second model call.
            return spent >= (long)(_plans.FreeMonthlyBudgetUsd * 1_000_000m);
        }

        /// <summary>Cost in micro-dollars. Price per million tokens × tokens = micro-dollars.</summary>
        public static long EstimateMicroUsd(AiCallUsage call, PlanOptions plans)
        {
            if (!plans.Prices.TryGetValue(call.Model, out var price)) return 0;

            var cost = call.InputTokens * price.InputPerMillionUsd
                       + (call.OutputTokens + call.ThoughtTokens) * price.OutputPerMillionUsd;

            return (long)Math.Ceiling(cost);
        }

        private async Task RecordSpendAsync(AiReservation reservation)
        {
            var calls = _gate.CallsSince(reservation.CallIndexAtStart).ToList();
            if (calls.Count == 0) return;

            long micro = 0;
            foreach (var call in calls)
            {
                if (!_plans.Prices.ContainsKey(call.Model))
                {
                    _logger.LogWarning(
                        "No price configured for model {Model}; its spend is not counted. Add Plans:Prices:{Model}.",
                        call.Model, call.Model);
                }

                var cost = EstimateMicroUsd(call, _plans);
                micro += cost;

                // No user id: this is for seeing what features cost, not who
                // used them.
                _logger.LogInformation(
                    "AI usage {Feature} {Model}: input {Input}, output {Output}, thinking {Thought} tokens, ~${Cost:F5}",
                    reservation.Feature, call.Model, call.InputTokens, call.OutputTokens,
                    call.ThoughtTokens, cost / 1_000_000m);
            }

            var key = MonthKey(UtcNow);
            var now = UtcNow;

            try
            {
                await _db.Database.ExecuteSqlAsync($"""
                    INSERT INTO "AiSpends" ("PeriodKey", "IsFreeTier", "MicroUsd", "Calls", "UpdatedAtUtc")
                    VALUES ({key}, {reservation.IsFreeTier}, {micro}, {(long)calls.Count}, {now})
                    ON CONFLICT ("PeriodKey", "IsFreeTier")
                    DO UPDATE SET "MicroUsd" = "AiSpends"."MicroUsd" + excluded."MicroUsd",
                                  "Calls" = "AiSpends"."Calls" + excluded."Calls",
                                  "UpdatedAtUtc" = excluded."UpdatedAtUtc"
                    """, CancellationToken.None);
            }
            catch (Exception ex)
            {
                // The student already has their answer. Failing the request
                // because the spend tally could not be written would charge
                // them for nothing; log it instead.
                _logger.LogError(ex, "Could not record AI spend for {Feature}", reservation.Feature);
            }
        }
    }
}
