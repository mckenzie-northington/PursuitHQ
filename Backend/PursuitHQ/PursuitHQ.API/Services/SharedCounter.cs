using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// Counts something against a limit across every copy of the API.
    ///
    /// Counted in memory, a limit of 20 sign-in attempts becomes 40 with a
    /// second server, and starts again at zero on every deploy.
    /// </summary>
    public class SharedCounter
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly TimeProvider _time;
        private readonly ILogger<SharedCounter> _logger;

        public SharedCounter(IServiceScopeFactory scopes, TimeProvider time, ILogger<SharedCounter> logger)
        {
            _scopes = scopes;
            _time = time;
            _logger = logger;
        }

        /// <summary>
        /// Takes one from the allowance for this window, or returns false when
        /// it is used up. <paramref name="who"/> is hashed, so no addresses or
        /// ids are written down.
        /// </summary>
        public async Task<bool> TryTakeAsync(
            string what, string who, int limit, TimeSpan window, CancellationToken ct = default)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            var start = now.Ticks / window.Ticks;
            var expires = new DateTime((start + 1) * window.Ticks, DateTimeKind.Utc);
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(who)))[..32];
            var key = $"{what}:{hash}:{start}";

            try
            {
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                // One statement, for the reason EntitlementService gives: no row
                // comes back once the limit is reached.
                var rows = await db.Database.SqlQuery<int>($"""
                    INSERT INTO "RateCounters" ("Key", "Used", "ExpiresAtUtc")
                    VALUES ({key}, 1, {expires})
                    ON CONFLICT ("Key") DO UPDATE SET "Used" = "RateCounters"."Used" + 1
                    WHERE "RateCounters"."Used" < {limit}
                    RETURNING "Used" AS "Value"
                    """).ToListAsync(ct);

                return rows.Count > 0;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Allowed through. If the database is down the request fails on
                // its own; if only this failed, a limit is not worth an outage.
                _logger.LogError(ex, "Could not count {What} against its limit.", what);
                return true;
            }
        }
    }

    /// <summary>
    /// Plugs <see cref="SharedCounter"/> into ASP.NET's rate limiting. Counting
    /// needs the database, so only the asynchronous path can say yes; the
    /// middleware tries the other one first and then comes here.
    /// </summary>
    public sealed class SharedRateLimiter : RateLimiter
    {
        private readonly SharedCounter _counter;
        private readonly string _what;
        private readonly string _who;
        private readonly int _limit;
        private readonly TimeSpan _window;
        private long _lastUsed = Environment.TickCount64;

        public SharedRateLimiter(SharedCounter counter, string what, string who, int limit, TimeSpan window)
        {
            _counter = counter;
            _what = what;
            _who = who;
            _limit = limit;
            _window = window;
        }

        // Nothing is held here, so an unused limiter can be dropped at once.
        public override TimeSpan? IdleDuration =>
            TimeSpan.FromMilliseconds(Environment.TickCount64 - Interlocked.Read(ref _lastUsed));

        public override RateLimiterStatistics? GetStatistics() => null;

        protected override RateLimitLease AttemptAcquireCore(int permitCount) => Lease.Refused;

        protected override async ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken ct)
        {
            Interlocked.Exchange(ref _lastUsed, Environment.TickCount64);
            return await _counter.TryTakeAsync(_what, _who, _limit, _window, ct) ? Lease.Granted : Lease.Refused;
        }

        private sealed class Lease : RateLimitLease
        {
            public static readonly Lease Granted = new(true);
            public static readonly Lease Refused = new(false);

            private Lease(bool acquired) => IsAcquired = acquired;

            public override bool IsAcquired { get; }
            public override IEnumerable<string> MetadataNames => Array.Empty<string>();

            public override bool TryGetMetadata(string metadataName, out object? metadata)
            {
                metadata = null;
                return false;
            }
        }
    }
}
