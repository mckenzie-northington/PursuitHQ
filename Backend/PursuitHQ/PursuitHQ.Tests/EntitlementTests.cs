using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using PursuitHQ.API.Data;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;
using Xunit;

namespace PursuitHQ.Tests
{
    /// <summary>
    /// AI credits are money. These tests hold the rules that keep them honest:
    /// limits are enforced, credits refill once per period paid for, a failed call gives the
    /// credit back, requests sent at once cannot beat the limit, an expired
    /// pass is Free, and one student's usage never touches another's.
    /// </summary>
    public class EntitlementTests
    {
        private const string Alice = "user-alice";
        private const string Bob = "user-bob";

        private static readonly DateTime December = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

        // ---------- fixtures ----------

        public sealed class FixedTime : TimeProvider
        {
            public DateTimeOffset Now { get; set; }

            public FixedTime(DateTime utc) => Now = new DateTimeOffset(utc);

            public override DateTimeOffset GetUtcNow() => Now;
        }

        public static PlanOptions Plans(decimal freeBudget = 15m) => new()
        {
            FreeMonthlyBudgetUsd = freeBudget,
            MaxGradedSubmissionsPerTest = 2,
            Limits =
            {
                ["StudyChat"] = new FeatureLimit { FreeLimit = 10, FreePeriod = LimitPeriod.Lifetime, ProLimit = 300 },
                ["StudyTools"] = new FeatureLimit { FreeLimit = 2, FreePeriod = LimitPeriod.Lifetime, ProLimit = 50 },
                ["ResumeAi"] = new FeatureLimit { FreeLimit = 1, FreePeriod = LimitPeriod.Lifetime, ProLimit = 15 },
                ["JobMatch"] = new FeatureLimit { FreeLimit = 1, FreePeriod = LimitPeriod.Lifetime, ProLimit = 20 },
                ["SyllabusImport"] = new FeatureLimit { FreeLimit = 2, FreePeriod = LimitPeriod.Lifetime, ProLimit = 10 },
                ["HomeworkHelp"] = new FeatureLimit { FreeLimit = 3, FreePeriod = LimitPeriod.Lifetime, ProLimit = 75 }
            },
            Calls =
            {
                ["StudyChat"] = new AiCallSettings { Model = "gemini-3.5-flash-lite", MaxOutputTokens = 1200 }
            },
            Prices =
            {
                ["gemini-3.5-flash-lite"] = new ModelPrice { InputPerMillionUsd = 0.30m, OutputPerMillionUsd = 2.50m }
            }
        };

        private static EntitlementService Service(
            ApplicationDbContext db, TimeProvider time, PlanOptions? plans = null, AiCallGate? gate = null) =>
            new(db, Options.Create(plans ?? Plans()), gate ?? new AiCallGate(), time,
                NullLogger<EntitlementService>.Instance);

        private static TestDb WithUsers(params string[] ids)
        {
            var fixture = new TestDb();
            foreach (var id in ids)
            {
                var user = fixture.AddUser(id, id.Replace("user-", ""));
                user.EmailConfirmed = true;
            }
            fixture.Db.SaveChanges();
            return fixture;
        }

        private static void MakePro(ApplicationDbContext db, string userId, PlanTier tier,
            SubscriptionStatus status, DateTime? expiresUtc)
        {
            var user = db.Users.Single(u => u.Id == userId);
            user.PlanTier = tier;
            user.SubscriptionStatus = status;
            user.PlanExpiresAtUtc = expiresUtc;
            db.SaveChanges();
        }

        // ---------- plan rules ----------

        [Theory]
        [InlineData(PlanTier.Free, SubscriptionStatus.Active, 10, false)]
        [InlineData(PlanTier.ProMonthly, SubscriptionStatus.Active, 10, true)]
        [InlineData(PlanTier.ProMonthly, SubscriptionStatus.Active, -1, false)]
        [InlineData(PlanTier.ProMonthly, SubscriptionStatus.PastDue, -1, true)]   // keeps access while Stripe retries
        [InlineData(PlanTier.ProMonthly, SubscriptionStatus.Canceled, 5, true)]   // paid period not over yet
        [InlineData(PlanTier.ProMonthly, SubscriptionStatus.Canceled, -1, false)]
        [InlineData(PlanTier.ProMonthly, SubscriptionStatus.Expired, 10, false)]
        [InlineData(PlanTier.SemesterPass, SubscriptionStatus.Active, 30, true)]
        [InlineData(PlanTier.SemesterPass, SubscriptionStatus.Active, -1, false)] // expired pass is Free
        [InlineData(PlanTier.SemesterPass, SubscriptionStatus.None, 30, false)]
        public void Plan_rules(PlanTier tier, SubscriptionStatus status, int daysLeft, bool expected)
        {
            Assert.Equal(expected,
                EntitlementService.IsPro(tier, status, December.AddDays(daysLeft), December));
        }

        [Fact]
        public void A_pass_with_no_expiry_is_not_pro()
        {
            Assert.False(EntitlementService.IsPro(
                PlanTier.SemesterPass, SubscriptionStatus.Active, null, December));
        }

        [Fact]
        public async Task An_expired_pass_gets_free_limits_on_every_check()
        {
            using var fixture = WithUsers(Alice);
            MakePro(fixture.Db, Alice, PlanTier.SemesterPass, SubscriptionStatus.Active, December.AddDays(-1));
            var service = Service(fixture.Db, new FixedTime(December));

            var plan = await service.GetPlanAsync(Alice);
            Assert.False(plan.IsPro);
            Assert.Equal(PlanTier.Free, plan.Tier);

            // Free StudyTools limit is 2, one-time.
            Assert.True((await service.ReserveAsync(Alice, AiFeature.StudyTools)).Granted);
            Assert.True((await service.ReserveAsync(Alice, AiFeature.StudyTools)).Granted);
            var third = await service.ReserveAsync(Alice, AiFeature.StudyTools);

            Assert.False(third.Granted);
            Assert.Equal("LimitReached", third.DeniedReason);
            Assert.Equal(LimitPeriod.Lifetime, third.Period);
            Assert.Null(third.ResetsAtUtc);
        }

        // ---------- limits ----------

        [Fact]
        public async Task Free_starter_credits_run_out_and_do_not_come_back_next_month()
        {
            using var fixture = WithUsers(Alice);
            var time = new FixedTime(December);
            var service = Service(fixture.Db, time);

            Assert.True((await service.ReserveAsync(Alice, AiFeature.ResumeAi)).Granted);
            Assert.False((await service.ReserveAsync(Alice, AiFeature.ResumeAi)).Granted);

            time.Now = time.Now.AddMonths(1);
            Assert.False((await service.ReserveAsync(Alice, AiFeature.ResumeAi)).Granted);
        }

        [Fact]
        public async Task Free_syllabus_imports_are_two_for_good()
        {
            using var fixture = WithUsers(Alice);
            var time = new FixedTime(December);
            var service = Service(fixture.Db, time);

            Assert.True((await service.ReserveAsync(Alice, AiFeature.SyllabusImport)).Granted);
            Assert.True((await service.ReserveAsync(Alice, AiFeature.SyllabusImport)).Granted);

            time.Now = time.Now.AddMonths(1);
            var refused = await service.ReserveAsync(Alice, AiFeature.SyllabusImport);
            Assert.False(refused.Granted);
            Assert.Null(refused.ResetsAtUtc);
        }

        private static async Task UseAllSyllabusImports(EntitlementService service)
        {
            for (var i = 0; i < 10; i++)
            {
                Assert.True((await service.ReserveAsync(Alice, AiFeature.SyllabusImport)).Granted);
            }

            Assert.False((await service.ReserveAsync(Alice, AiFeature.SyllabusImport)).Granted);
        }

        [Fact]
        public async Task A_semester_pass_gives_exactly_four_sets_of_credits()
        {
            using var fixture = WithUsers(Alice);
            var ends = December.AddDays(120);
            MakePro(fixture.Db, Alice, PlanTier.SemesterPass, SubscriptionStatus.Active, ends);
            var time = new FixedTime(December);
            var service = Service(fixture.Db, time);

            for (var set = 1; set <= 4; set++)
            {
                await UseAllSyllabusImports(service);

                // Still none a second before the refill, whatever the calendar says.
                var refill = December.AddDays(30 * set);
                time.Now = new DateTimeOffset(refill.AddSeconds(-1));
                var refused = await service.ReserveAsync(Alice, AiFeature.SyllabusImport);
                Assert.False(refused.Granted);
                Assert.Equal(set < 4 ? refill : null, refused.ResetsAtUtc);

                time.Now = new DateTimeOffset(refill);
            }

            Assert.False((await service.GetPlanAsync(Alice)).IsPro);
        }

        [Fact]
        public async Task A_second_pass_adds_sets_without_refilling_the_current_one()
        {
            using var fixture = WithUsers(Alice);
            MakePro(fixture.Db, Alice, PlanTier.SemesterPass, SubscriptionStatus.Active, December.AddDays(10));
            var service = Service(fixture.Db, new FixedTime(December));
            await UseAllSyllabusImports(service);

            MakePro(fixture.Db, Alice, PlanTier.SemesterPass, SubscriptionStatus.Active, December.AddDays(130));

            var refused = await service.ReserveAsync(Alice, AiFeature.SyllabusImport);
            Assert.False(refused.Granted);
            Assert.Equal(December.AddDays(10), refused.ResetsAtUtc);
        }

        [Fact]
        public async Task Monthly_credits_refill_when_the_subscription_renews_not_on_the_first()
        {
            using var fixture = WithUsers(Alice);
            var renews = December.AddMonths(1);
            MakePro(fixture.Db, Alice, PlanTier.ProMonthly, SubscriptionStatus.Active, renews);
            var time = new FixedTime(December);
            var service = Service(fixture.Db, time);
            await UseAllSyllabusImports(service);

            time.Now = new DateTimeOffset(new DateTime(2027, 1, 2, 0, 0, 0, DateTimeKind.Utc));
            var refused = await service.ReserveAsync(Alice, AiFeature.SyllabusImport);
            Assert.False(refused.Granted);
            Assert.Equal(renews, refused.ResetsAtUtc);

            // Stripe took the next payment and moved the period on.
            time.Now = new DateTimeOffset(renews.AddMinutes(1));
            MakePro(fixture.Db, Alice, PlanTier.ProMonthly, SubscriptionStatus.Active, renews.AddMonths(1));

            var renewed = await service.ReserveAsync(Alice, AiFeature.SyllabusImport);
            Assert.True(renewed.Granted);
            Assert.Equal(1, renewed.Used);
        }

        [Fact]
        public async Task A_cancelled_subscription_promises_no_refill()
        {
            using var fixture = WithUsers(Alice);
            MakePro(fixture.Db, Alice, PlanTier.ProMonthly, SubscriptionStatus.Active, December.AddDays(20));
            fixture.Db.Users.Single(u => u.Id == Alice).PlanCancelAtPeriodEnd = true;
            fixture.Db.SaveChanges();
            var service = Service(fixture.Db, new FixedTime(December));
            await UseAllSyllabusImports(service);

            var refused = await service.ReserveAsync(Alice, AiFeature.SyllabusImport);
            Assert.Null(refused.ResetsAtUtc);
            Assert.Contains("ends before they refill", PursuitHQ.API.DTOs.AiLimitErrorDto.From(refused).Message);
        }

        [Fact]
        public async Task Pro_gets_pro_limits_monthly()
        {
            using var fixture = WithUsers(Alice);
            MakePro(fixture.Db, Alice, PlanTier.ProMonthly, SubscriptionStatus.Active, December.AddDays(20));
            var service = Service(fixture.Db, new FixedTime(December));

            var usage = await service.GetUsageAsync(Alice);
            var tools = usage.Features.Single(f => f.Feature == AiFeature.StudyTools);

            Assert.True(usage.Plan.IsPro);
            Assert.Equal(50, tools.Limit);
            Assert.Equal(LimitPeriod.Monthly, tools.Period);
        }

        [Fact]
        public async Task Unverified_email_is_refused_and_uses_nothing()
        {
            using var fixture = new TestDb();
            fixture.AddUser(Alice, "alice"); // EmailConfirmed defaults to false
            var service = Service(fixture.Db, new FixedTime(December));

            var refused = await service.ReserveAsync(Alice, AiFeature.StudyChat);

            Assert.False(refused.Granted);
            Assert.Equal("EmailNotVerified", refused.DeniedReason);
            Assert.Empty(fixture.Db.AiUsageCounters);
        }

        // ---------- refunds ----------

        [Fact]
        public async Task A_refund_gives_the_credit_back_exactly_once()
        {
            using var fixture = WithUsers(Alice);
            var service = Service(fixture.Db, new FixedTime(December));

            var credit = await service.ReserveAsync(Alice, AiFeature.JobMatch);
            Assert.True(credit.Granted);

            await service.RefundAsync(credit);
            await service.RefundAsync(credit); // second call is a no-op

            fixture.Db.ChangeTracker.Clear();
            Assert.Equal(0, fixture.Db.AiUsageCounters.Single().Used);

            // ...so the one free match is still there.
            Assert.True((await service.ReserveAsync(Alice, AiFeature.JobMatch)).Granted);
        }

        [Fact]
        public async Task A_completed_credit_is_not_refunded()
        {
            using var fixture = WithUsers(Alice);
            var service = Service(fixture.Db, new FixedTime(December));

            var credit = await service.ReserveAsync(Alice, AiFeature.JobMatch);
            await service.CompleteAsync(credit);
            await service.RefundAsync(credit); // the finally block in every controller

            fixture.Db.ChangeTracker.Clear();
            Assert.Equal(1, fixture.Db.AiUsageCounters.Single().Used);
        }

        // ---------- isolation ----------

        [Fact]
        public async Task One_student_cannot_affect_another_students_credits()
        {
            using var fixture = WithUsers(Alice, Bob);
            var service = Service(fixture.Db, new FixedTime(December));

            Assert.True((await service.ReserveAsync(Alice, AiFeature.ResumeAi)).Granted);
            Assert.False((await service.ReserveAsync(Alice, AiFeature.ResumeAi)).Granted);

            // Bob still has his own.
            var bobs = await service.ReserveAsync(Bob, AiFeature.ResumeAi);
            Assert.True(bobs.Granted);

            // Refunding Bob's credit touches only Bob's counter.
            await service.RefundAsync(bobs);
            fixture.Db.ChangeTracker.Clear();

            Assert.Equal(1, fixture.Db.AiUsageCounters.Single(c => c.UserId == Alice).Used);
            Assert.Equal(0, fixture.Db.AiUsageCounters.Single(c => c.UserId == Bob).Used);

            var aliceView = await service.GetUsageAsync(Alice);
            Assert.Equal(0, aliceView.Features.Single(f => f.Feature == AiFeature.ResumeAi).Remaining);
        }

        // ---------- free-tier budget ----------

        [Fact]
        public async Task Pausing_ai_refuses_everybody_and_takes_no_credit()
        {
            using var fixture = WithUsers(Alice, Bob);
            MakePro(fixture.Db, Bob, PlanTier.ProMonthly, SubscriptionStatus.Active, December.AddDays(20));

            var plans = Plans();
            plans.AiPaused = true;
            var gate = new AiCallGate();
            var service = Service(fixture.Db, new FixedTime(December), plans, gate);

            foreach (var user in new[] { Alice, Bob })
            {
                foreach (var feature in Enum.GetValues<AiFeature>())
                {
                    var refused = await service.ReserveAsync(user, feature);
                    Assert.False(refused.Granted);
                    Assert.Equal("AiPaused", refused.DeniedReason);
                    Assert.False(await service.HasCreditAsync(user, feature));
                }

                // Grading takes no credit, but would still call the model.
                Assert.False((await service.ReserveIncludedAsync(user, AiFeature.StudyTools)).Granted);
            }

            Assert.Empty(fixture.Db.AiUsageCounters);

            plans.AiPaused = false;
            Assert.True((await service.ReserveAsync(Alice, AiFeature.StudyChat)).Granted);
        }

        [Fact]
        public async Task Free_ai_pauses_when_the_monthly_budget_is_spent_but_pro_does_not()
        {
            using var fixture = WithUsers(Alice, Bob);
            MakePro(fixture.Db, Bob, PlanTier.ProMonthly, SubscriptionStatus.Active, December.AddDays(20));

            fixture.Db.AiSpends.Add(new AiSpend
            {
                PeriodKey = "2026-12",
                IsFreeTier = true,
                MicroUsd = 15_000_000, // $15
                UpdatedAtUtc = December
            });
            fixture.Db.SaveChanges();

            var service = Service(fixture.Db, new FixedTime(December));

            var free = await service.ReserveAsync(Alice, AiFeature.StudyChat);
            Assert.False(free.Granted);
            Assert.Equal("FreeTierPaused", free.DeniedReason);

            Assert.True((await service.ReserveAsync(Bob, AiFeature.StudyChat)).Granted);
        }

        [Fact]
        public async Task Spend_is_recorded_from_reported_tokens_even_on_refund()
        {
            using var fixture = WithUsers(Alice);
            var gate = new AiCallGate();
            var service = Service(fixture.Db, new FixedTime(December), gate: gate);

            var credit = await service.ReserveAsync(Alice, AiFeature.StudyChat);

            // 10,000 in at $0.30/M = $0.003; 1,000 out + 200 thinking at $2.50/M = $0.003.
            gate.Record(new AiCallUsage("gemini-3.5-flash-lite", 10_000, 1_000, 200));
            await service.RefundAsync(credit);

            fixture.Db.ChangeTracker.Clear();
            var spend = fixture.Db.AiSpends.Single();

            Assert.True(spend.IsFreeTier);
            Assert.Equal(6_000, spend.MicroUsd);
            Assert.Equal(1, spend.Calls);
        }

        // ---------- concurrency ----------

        /// <summary>
        /// Twenty requests for the last credits at once. With a read-then-write
        /// check several would see "credits left" and all go through; the
        /// single conditional upsert lets exactly the limit through.
        ///
        /// Runs against a SQLite file with a connection per request, so the
        /// requests really are separate. PostgreSQL behaves the same way
        /// through row locks; set PURSUITHQ_TEST_POSTGRES to also run
        /// <see cref="Simultaneous_requests_cannot_beat_the_limit_on_postgres"/>.
        /// </summary>
        [Fact]
        public async Task Simultaneous_requests_cannot_beat_the_limit()
        {
            var path = Path.Combine(Path.GetTempPath(), $"pursuithq-test-{Guid.NewGuid():N}.db");
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                DefaultTimeout = 30,
                Pooling = false
            }.ToString();

            DbContextOptions<ApplicationDbContext> Options() =>
                new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connectionString).Options;

            try
            {
                await using (var setup = new ApplicationDbContext(Options()))
                {
                    await setup.Database.EnsureCreatedAsync();
                    await setup.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
                    setup.Users.Add(new ApplicationUser
                    {
                        Id = Alice, UserName = "alice@example.edu", Email = "alice@example.edu",
                        EmailConfirmed = true
                    });
                    await setup.SaveChangesAsync();
                }

                var granted = await RaceAsync(() => new ApplicationDbContext(Options()), requests: 20);

                // StudyChat free limit is 10.
                Assert.Equal(10, granted);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                foreach (var file in new[] { path, path + "-wal", path + "-shm" })
                {
                    if (File.Exists(file)) File.Delete(file);
                }
            }
        }

        /// <summary>
        /// The same race against real PostgreSQL. Skipped unless
        /// PURSUITHQ_TEST_POSTGRES holds a connection string to a disposable
        /// LOCAL database - the test creates and drops its own schema in it.
        /// Never point it at the production database.
        /// </summary>
        [Fact]
        public async Task Simultaneous_requests_cannot_beat_the_limit_on_postgres()
        {
            var connectionString = Environment.GetEnvironmentVariable("PURSUITHQ_TEST_POSTGRES");
            if (string.IsNullOrWhiteSpace(connectionString)) return;

            var builder = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Database = $"pursuithq_test_{Guid.NewGuid():N}"
            };

            DbContextOptions<ApplicationDbContext> Options() =>
                new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(builder.ToString()).Options;

            await using (var setup = new ApplicationDbContext(Options()))
            {
                await setup.Database.EnsureCreatedAsync();
                setup.Users.Add(new ApplicationUser
                {
                    Id = Alice, UserName = "alice@example.edu", Email = "alice@example.edu",
                    EmailConfirmed = true
                });
                await setup.SaveChangesAsync();
            }

            try
            {
                var granted = await RaceAsync(() => new ApplicationDbContext(Options()), requests: 40);
                Assert.Equal(10, granted);
            }
            finally
            {
                await using var cleanup = new ApplicationDbContext(Options());
                await cleanup.Database.EnsureDeletedAsync();
            }
        }

        private static async Task<int> RaceAsync(Func<ApplicationDbContext> newContext, int requests)
        {
            var start = new TaskCompletionSource();

            var tasks = Enumerable.Range(0, requests).Select(async _ =>
            {
                await start.Task;
                await using var db = newContext();
                var service = Service(db, new FixedTime(December));
                var credit = await service.ReserveAsync(Alice, AiFeature.StudyChat);
                return credit.Granted;
            }).ToList();

            start.SetResult();
            var results = await Task.WhenAll(tasks);
            return results.Count(granted => granted);
        }

        // ---------- the gate ----------

        /// <summary>A handler that fails the test if the model is ever reached.</summary>
        private sealed class Unreachable : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken ct) =>
                throw new InvalidOperationException("Gemini was called.");
        }

        private sealed class Canned : HttpMessageHandler
        {
            private readonly string _body;
            public string? LastRequest { get; private set; }

            public Canned(string body) => _body = body;

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken ct)
            {
                LastRequest = await request.Content!.ReadAsStringAsync(ct);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(_body)
                };
            }
        }

        private static GeminiAiService Gemini(HttpMessageHandler handler, AiCallGate gate) =>
            new(new HttpClient(handler),
                Options.Create(new AiOptions { ApiKey = "test-key-not-real" }),
                NullLogger<GeminiAiService>.Instance,
                gate);

        private static readonly AiCallSettings Chat = new()
        {
            Model = "gemini-3.5-flash-lite", MaxOutputTokens = 1200, ThinkingLevel = "minimal"
        };

        [Fact]
        public async Task No_gemini_call_without_a_reserved_credit()
        {
            var ai = Gemini(new Unreachable(), new AiCallGate());

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                ai.CompleteAsync(new AiPrompt { System = "s", Input = "i" }, Chat));

            Assert.Contains("reserved credit", ex.Message);
        }

        [Fact]
        public async Task Every_call_sends_an_output_cap_and_thinking_level_and_reports_usage()
        {
            using var fixture = WithUsers(Alice);
            var gate = new AiCallGate();
            var service = Service(fixture.Db, new FixedTime(December), gate: gate);
            await service.ReserveAsync(Alice, AiFeature.StudyChat);

            var handler = new Canned("""
                {"status":"completed","output_text":"Mitochondria make ATP.",
                 "usage":{"total_input_tokens":62,"total_output_tokens":171,"total_thought_tokens":297}}
                """);

            var text = await Gemini(handler, gate).CompleteAsync(new AiPrompt { System = "s", Input = "i" }, Chat);

            Assert.Equal("Mitochondria make ATP.", text);
            Assert.Contains("\"max_output_tokens\":1200", handler.LastRequest);
            Assert.Contains("\"thinking_level\":\"minimal\"", handler.LastRequest);

            var usage = Assert.Single(gate.Calls);
            Assert.Equal(62, usage.InputTokens);
            Assert.Equal(171, usage.OutputTokens);
            Assert.Equal(297, usage.ThoughtTokens);
        }

        [Fact]
        public async Task An_answer_cut_off_at_the_cap_is_a_failure_not_a_reply()
        {
            using var fixture = WithUsers(Alice);
            var gate = new AiCallGate();
            var service = Service(fixture.Db, new FixedTime(December), gate: gate);
            await service.ReserveAsync(Alice, AiFeature.StudyChat);

            var handler = new Canned("""
                {"status":"incomplete","output_text":"",
                 "usage":{"total_input_tokens":5000,"total_output_tokens":0,"total_thought_tokens":1200}}
                """);

            await Assert.ThrowsAsync<AiIncompleteException>(() =>
                Gemini(handler, gate).CompleteAsync(new AiPrompt { System = "s", Input = "i" }, Chat));

            // Still counted: Google bills the thinking even when nothing usable came back.
            Assert.Equal(1200, Assert.Single(gate.Calls).ThoughtTokens);
        }
    }
}
