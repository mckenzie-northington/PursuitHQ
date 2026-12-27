using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;
using PursuitHQ.API.Models;

namespace PursuitHQ.API.Services
{
    public interface IEmailQueue
    {
        /// <summary>
        /// Hands an already-rendered email to the background sender.
        ///
        /// Never waits on the email provider and never throws. Confirmation
        /// emails are sent from inside a request, and a provider having a bad
        /// minute must not turn into a failed save of the thing the student
        /// actually asked for.
        /// </summary>
        void Enqueue(EmailMessage message);
    }

    /// <summary>
    /// The queue is a table, so an email survives a restart or a deploy, and
    /// any copy of the API can send it. Some of these have to arrive: billing
    /// confirmations set out the terms somebody agreed to.
    /// </summary>
    public class EmailQueue : IEmailQueue
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly TimeProvider _time;
        private readonly ILogger<EmailQueue> _logger;

        /// <summary>Wakes this copy's sender, so mail does not wait for the next sweep.</summary>
        private readonly Channel<bool> _wake =
            Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

        public EmailQueue(IServiceScopeFactory scopes, TimeProvider time, ILogger<EmailQueue> logger)
        {
            _scopes = scopes;
            _time = time;
            _logger = logger;
        }

        // Synchronous: one small insert, and callers include code with no async
        // path. Its own scope, so a caller's unsaved changes are never swept in.
        public void Enqueue(EmailMessage message)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                db.QueuedEmails.Add(new QueuedEmail
                {
                    ToAddress = message.ToAddress,
                    ToName = message.ToName,
                    Subject = message.Subject,
                    HtmlBody = message.HtmlBody,
                    TextBody = message.TextBody,
                    UnsubscribeUrl = message.UnsubscribeUrl,
                    NextAttemptAtUtc = _time.GetUtcNow().UtcDateTime
                });

                db.SaveChanges();
                _wake.Writer.TryWrite(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not queue \"{Subject}\".", message.Subject);
            }
        }

        /// <summary>Returns when something is queued here, or after the given time.</summary>
        public async Task WaitAsync(TimeSpan atMost, CancellationToken ct)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(atMost);

            try
            {
                await _wake.Reader.ReadAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Time for a sweep.
            }
        }
    }

    /// <summary>
    /// Sends what is in the queue. Every copy of the API runs one; each email
    /// is claimed by one of them.
    /// </summary>
    public class EmailQueueWorker : BackgroundService
    {
        /// <summary>
        /// For retries, and mail left by a copy that stopped. No more often than
        /// reminders run, so that this does not keep the database awake.
        /// </summary>
        private static readonly TimeSpan Sweep = TimeSpan.FromMinutes(5);

        /// <summary>Longer than a send can take, so nobody else picks it up meanwhile.</summary>
        private static readonly TimeSpan Claim = TimeSpan.FromMinutes(5);

        private const int BatchSize = 20;
        public const int MaxAttempts = 5;

        private readonly EmailQueue _queue;
        private readonly IServiceProvider _services;
        private readonly TimeProvider _time;
        private readonly ILogger<EmailQueueWorker> _logger;

        public EmailQueueWorker(
            EmailQueue queue, IServiceProvider services, TimeProvider time, ILogger<EmailQueueWorker> logger)
        {
            _queue = queue;
            _services = services;
            _time = time;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    try
                    {
                        await SendDueAsync(stoppingToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // One bad round must not end the loop - that would stop
                        // every later email silently.
                        _logger.LogError(ex, "Could not work through the email queue.");
                    }

                    await _queue.WaitAsync(Sweep, stoppingToken);
                }
            }
            catch (OperationCanceledException)
            {
                // Shutting down.
            }
        }

        /// <summary>Sends everything due now.</summary>
        public async Task SendDueAsync(CancellationToken ct = default)
        {
            while (true)
            {
                // A scope per batch: IEmailService may be a typed HttpClient,
                // which must not be held for the life of the application.
                using var scope = _services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var email = scope.ServiceProvider.GetRequiredService<IEmailService>();

                var now = _time.GetUtcNow().UtcDateTime;
                var due = await db.QueuedEmails.AsNoTracking()
                    .Where(m => m.NextAttemptAtUtc <= now)
                    .OrderBy(m => m.Id)
                    .Take(BatchSize)
                    .ToListAsync(ct);

                if (due.Count == 0) return;

                foreach (var item in due) await SendAsync(db, email, item, ct);
            }
        }

        private async Task SendAsync(
            ApplicationDbContext db, IEmailService email, QueuedEmail item, CancellationToken ct)
        {
            var row = db.QueuedEmails.Where(m => m.Id == item.Id);
            var attempt = item.Attempts + 1;
            var claimedUntil = _time.GetUtcNow().UtcDateTime + Claim;

            var claimed = await row
                .Where(m => m.Attempts == item.Attempts)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(m => m.Attempts, attempt)
                    .SetProperty(m => m.NextAttemptAtUtc, claimedUntil), ct);

            if (claimed == 0) return;

            string? error;
            try
            {
                var result = await email.SendAsync(new EmailMessage(
                    item.ToAddress, item.ToName, item.Subject, item.HtmlBody, item.TextBody,
                    item.UnsubscribeUrl, $"queued-email-{item.Id}"), ct);

                error = result.Sent ? null : result.Error ?? "unknown";
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                error = ex.Message;
            }

            if (error is null)
            {
                // Not cancellable: it has gone, and must not go again.
                await row.ExecuteDeleteAsync(CancellationToken.None);
            }
            else if (attempt >= MaxAttempts)
            {
                _logger.LogError("Gave up on \"{Subject}\" after {Attempts} tries: {Error}", item.Subject, attempt, error);
                await row.ExecuteDeleteAsync(CancellationToken.None);
            }
            else
            {
                // 5, 10, 20, then 40 minutes.
                var next = _time.GetUtcNow().UtcDateTime + TimeSpan.FromMinutes(5 * Math.Pow(2, attempt - 1));
                await row.ExecuteUpdateAsync(s => s.SetProperty(m => m.NextAttemptAtUtc, next), CancellationToken.None);
            }
        }
    }
}
