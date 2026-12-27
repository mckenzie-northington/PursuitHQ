using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// Lets one copy of the API at a time do a background job. Without it, two
    /// copies would each send every reminder.
    ///
    /// A lease in a table rather than a PostgreSQL advisory lock: those belong
    /// to a connection, and a connection pooler such as Neon's hands the same
    /// connection to somebody else. A lease also runs out by itself if the
    /// server holding it dies.
    /// </summary>
    public class JobLock
    {
        private static readonly TimeSpan Lease = TimeSpan.FromMinutes(3);
        private static readonly TimeSpan RenewEvery = TimeSpan.FromMinutes(1);

        private readonly IServiceScopeFactory _scopes;
        private readonly TimeProvider _time;
        private readonly ILogger<JobLock> _logger;

        /// <summary>This copy of the API.</summary>
        private readonly string _owner = Guid.NewGuid().ToString("N");

        public JobLock(IServiceScopeFactory scopes, TimeProvider time, ILogger<JobLock> logger)
        {
            _scopes = scopes;
            _time = time;
            _logger = logger;
        }

        /// <summary>
        /// Runs the job unless another copy has it. Afterwards the job stays
        /// taken for <paramref name="restFor"/>, so the other copies do not
        /// repeat a round that has just been done. False when it did not run.
        /// </summary>
        public async Task<bool> RunAsync(
            string job, TimeSpan restFor, Func<CancellationToken, Task> work, CancellationToken ct = default)
        {
            if (!await TryTakeAsync(job, Lease, ct)) return false;

            using var running = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var renewing = RenewAsync(job, running);

            try
            {
                await work(running.Token);
            }
            finally
            {
                running.Cancel();
                await renewing;
            }

            await TryTakeAsync(job, restFor, ct);
            return true;
        }

        /// <summary>Takes the job, or extends it when this copy already has it.</summary>
        private async Task<bool> TryTakeAsync(string job, TimeSpan duration, CancellationToken ct)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            var until = now + duration;

            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            return await db.Database.ExecuteSqlAsync($"""
                INSERT INTO "JobLeases" ("Name", "Owner", "UntilUtc")
                VALUES ({job}, {_owner}, {until})
                ON CONFLICT ("Name") DO UPDATE SET "Owner" = excluded."Owner", "UntilUtc" = excluded."UntilUtc"
                WHERE "JobLeases"."UntilUtc" < {now} OR "JobLeases"."Owner" = excluded."Owner"
                """, ct) > 0;
        }

        private async Task RenewAsync(string job, CancellationTokenSource running)
        {
            try
            {
                using var timer = new PeriodicTimer(RenewEvery, _time);

                while (await timer.WaitForNextTickAsync(running.Token))
                {
                    if (await TryTakeAsync(job, Lease, running.Token)) continue;

                    // Another copy has taken over; carrying on would do it twice.
                    _logger.LogWarning("Lost the lease on {Job}; stopping this run.", job);
                    running.Cancel();
                }
            }
            catch (OperationCanceledException)
            {
                // Finished.
            }
            catch (Exception ex)
            {
                // The lease may run out under the job, so stop it.
                _logger.LogError(ex, "Could not renew the lease on {Job}; stopping this run.", job);
                running.Cancel();
            }
        }
    }
}
