using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PursuitHQ.API.Data;
using PursuitHQ.API.Services;
using Xunit;

namespace PursuitHQ.Tests
{
    /// <summary>
    /// What several copies of the API share. Each test makes two of whatever it
    /// checks, on one database, the way two servers would.
    /// </summary>
    public sealed class SharedStateTests : IDisposable
    {
        private readonly TestDb _fixture = new();
        private readonly Clock _clock = new();
        private readonly FakeSender _sender = new();
        private readonly ServiceProvider _services;

        public SharedStateTests()
        {
            var connection = _fixture.Db.Database.GetDbConnection();

            _services = new ServiceCollection()
                .AddDbContext<ApplicationDbContext>(o => o.UseSqlite(connection))
                .AddSingleton<IEmailService>(_sender)
                .BuildServiceProvider();
        }

        public void Dispose()
        {
            _services.Dispose();
            _fixture.Dispose();
        }

        private IServiceScopeFactory Scopes => _services.GetRequiredService<IServiceScopeFactory>();

        // ---------- limits ----------

        [Fact]
        public async Task Two_servers_share_one_allowance()
        {
            var a = Counter();
            var b = Counter();

            Assert.True(await Take(a, "alice"));
            Assert.True(await Take(b, "alice"));
            Assert.False(await Take(a, "alice"));
            Assert.False(await Take(b, "alice"));
            Assert.True(await Take(b, "bob"));
        }

        [Fact]
        public async Task The_allowance_comes_back_in_the_next_window()
        {
            var counter = Counter();
            await Take(counter, "alice");
            await Take(counter, "alice");

            _clock.Now += TimeSpan.FromHours(1);

            Assert.True(await Take(counter, "alice"));
        }

        [Fact]
        public async Task Who_is_counted_is_not_written_down()
        {
            await Take(Counter(), "203.0.113.7");

            Assert.DoesNotContain("203.0.113.7", (await _fixture.Db.RateCounters.SingleAsync()).Key);
        }

        [Fact]
        public async Task The_limiter_refuses_once_the_allowance_is_used()
        {
            var limiter = new SharedRateLimiter(Counter(), "auth", "alice", 1, TimeSpan.FromHours(1));

            Assert.True((await limiter.AcquireAsync()).IsAcquired);
            Assert.False((await limiter.AcquireAsync()).IsAcquired);
        }

        // ---------- background jobs ----------

        [Fact]
        public async Task Only_one_server_does_a_round()
        {
            var a = Lock();
            var b = Lock();
            var ran = 0;

            Assert.True(await a.RunAsync("job", Minutes(4), async _ =>
            {
                ran++;
                Assert.False(await b.RunAsync("job", Minutes(4), _ => { ran++; return Task.CompletedTask; }));
            }));

            // Just done, so not again until the rest is over.
            Assert.False(await b.RunAsync("job", Minutes(4), _ => { ran++; return Task.CompletedTask; }));
            Assert.Equal(1, ran);

            _clock.Now += Minutes(5);
            Assert.True(await b.RunAsync("job", Minutes(4), _ => { ran++; return Task.CompletedTask; }));
            Assert.Equal(2, ran);
        }

        [Fact]
        public async Task A_job_that_failed_can_be_picked_up_by_another_server()
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Lock().RunAsync("job", Minutes(4), _ => throw new InvalidOperationException()));

            _clock.Now += Minutes(4);

            Assert.True(await Lock().RunAsync("job", Minutes(4), _ => Task.CompletedTask));
        }

        // ---------- email ----------

        [Fact]
        public async Task Queued_mail_survives_a_restart_and_goes_once()
        {
            Queue().Enqueue(Mail);

            await Worker().SendDueAsync();
            await Worker().SendDueAsync();

            Assert.Equal("Hello", Assert.Single(_sender.Sent).Subject);
            Assert.Empty(_fixture.Db.QueuedEmails);
        }

        [Fact]
        public async Task Mail_being_sent_by_one_server_is_left_alone_by_the_other()
        {
            Queue().Enqueue(Mail);
            _sender.During = () => Worker().SendDueAsync();

            await Worker().SendDueAsync();

            Assert.Single(_sender.Sent);
        }

        [Fact]
        public async Task Mail_that_failed_is_tried_again_with_the_same_key_then_dropped()
        {
            Queue().Enqueue(Mail);
            _sender.Fail = true;

            for (var i = 0; i < EmailQueueWorker.MaxAttempts + 2; i++)
            {
                await Worker().SendDueAsync();
                await Worker().SendDueAsync();
                _clock.Now += TimeSpan.FromHours(1);
            }

            Assert.Equal(EmailQueueWorker.MaxAttempts, _sender.Sent.Count);
            Assert.Single(_sender.Sent.Select(m => m.IdempotencyKey).Distinct());
            Assert.Empty(_fixture.Db.QueuedEmails);
        }

        // ---------- signing keys ----------

        [Fact]
        public void Signing_keys_written_by_one_server_are_read_by_another()
        {
            new DataProtectionKeyStore(Scopes).StoreElement(new System.Xml.Linq.XElement("key", "a"), "key-1");

            Assert.Equal("a", Assert.Single(new DataProtectionKeyStore(Scopes).GetAllElements()).Value);
        }

        // ---------- fixtures ----------

        private static readonly EmailMessage Mail = new("a@example.edu", "Alice", "Hello", "<p>Hi</p>", "Hi");

        private static TimeSpan Minutes(int n) => TimeSpan.FromMinutes(n);

        private SharedCounter Counter() => new(Scopes, _clock, NullLogger<SharedCounter>.Instance);
        private JobLock Lock() => new(Scopes, _clock, NullLogger<JobLock>.Instance);
        private EmailQueue Queue() => new(Scopes, _clock, NullLogger<EmailQueue>.Instance);
        private EmailQueueWorker Worker() => new(Queue(), _services, _clock, NullLogger<EmailQueueWorker>.Instance);

        private static Task<bool> Take(SharedCounter counter, string who) =>
            counter.TryTakeAsync("test", who, 2, TimeSpan.FromHours(1));

        private sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private sealed class FakeSender : IEmailService
        {
            public bool IsConfigured => true;
            public bool Fail { get; set; }
            public Func<Task>? During { get; set; }
            public List<EmailMessage> Sent { get; } = new();

            public async Task<EmailResult> SendAsync(EmailMessage message, CancellationToken ct = default)
            {
                Sent.Add(message);
                if (During is { } during) { During = null; await during(); }
                return Fail ? EmailResult.Failed("down") : EmailResult.Ok("1");
            }
        }
    }
}
