using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using PursuitHQ.API.Controllers;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;
using Stripe;
using Xunit;
using PlanTier = PursuitHQ.API.Models.PlanTier;
using SubscriptionStatus = PursuitHQ.API.Models.SubscriptionStatus;
using BillingService = PursuitHQ.API.Services.BillingService;
using ApiErrorDto = PursuitHQ.API.DTOs.ApiErrorDto;

namespace PursuitHQ.Tests
{
    /// <summary>
    /// Who gets Student Pro, and when. No network and no Stripe key: Stripe is
    /// a fake that answers with whatever state the test sets, which is exactly
    /// how the real code treats it - the webhook body is only read for ids,
    /// and the object is fetched fresh.
    /// </summary>
    public class StripeWebhookTests
    {
        private const string Alice = "user-alice";
        private const string Bob = "user-bob";
        private const string Secret = "whsec_test_secret";
        private const string MonthlyPrice = "price_monthly";
        private const string SemesterPrice = "price_semester";

        private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

        private static BillingOptions Options(bool enabled = true, bool allowLive = false) => new()
        {
            Enabled = enabled,
            AllowLiveKeys = allowLive,
            SecretKey = "sk_test_fake",
            WebhookSecret = Secret,
            MonthlyPriceId = MonthlyPrice,
            SemesterPriceId = SemesterPrice,
            AppUrl = "http://localhost:3000"
        };

        private sealed class Setup : IDisposable
        {
            public TestDb Fixture { get; } = new();
            public FakeStripe Stripe { get; } = new();
            public FakeEmail Email { get; } = new();

            public Setup()
            {
                var alice = Fixture.AddUser(Alice, "Alice");
                alice.EmailConfirmed = true;
                alice.StripeCustomerId = "cus_alice";

                var bob = Fixture.AddUser(Bob, "Bob");
                bob.EmailConfirmed = true;
                bob.StripeCustomerId = "cus_bob";

                Fixture.Db.SaveChanges();
            }

            public BillingService Billing(BillingOptions? options = null) =>
                new(Fixture.Db, Stripe, options ?? Options(), NullLogger<BillingService>.Instance, Email) { UtcNow = Now };

            public ApplicationUser User(string id)
            {
                Fixture.Db.ChangeTracker.Clear();
                return Fixture.Db.Users.Single(u => u.Id == id);
            }

            public bool IsPro(string id)
            {
                var u = User(id);
                return EntitlementService.IsPro(u.PlanTier, u.SubscriptionStatus, u.PlanExpiresAtUtc, Now);
            }

            public void Dispose() => Fixture.Dispose();
        }

        private sealed class FakeEmail : IEmailQueue
        {
            public List<EmailMessage> Sent { get; } = new();
            public void Enqueue(EmailMessage message) => Sent.Add(message);
        }

        private sealed class FakeStripe : IStripeGateway
        {
            public Dictionary<string, StripeSubscriptionState> Subscriptions { get; } = new();
            public Dictionary<string, StripeCheckoutState> Checkouts { get; } = new();
            public Dictionary<string, StripeChargeState> Charges { get; } = new();
            public List<string> Cancelled { get; } = new();
            public List<CheckoutRequest> CheckoutRequests { get; } = new();
            public bool FailCancel { get; set; }

            /// <summary>Customers Stripe says don't exist (e.g. test-mode ones after going live).</summary>
            public HashSet<string> MissingCustomers { get; } = new();
            public List<string?> Replaced { get; } = new();

            private static StripeException NoSuchCustomer() =>
                new(System.Net.HttpStatusCode.NotFound,
                    new StripeError { Code = "resource_missing", Param = "customer" }, "No such customer");

            public Task<string> CreateCustomerAsync(string userId, string email, string name, CancellationToken ct, string? replacing = null)
            {
                Replaced.Add(replacing);
                return Task.FromResult($"cus_new_{userId}");
            }

            public Task<string> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct)
            {
                if (MissingCustomers.Contains(request.CustomerId)) throw NoSuchCustomer();
                CheckoutRequests.Add(request);
                return Task.FromResult("https://checkout.stripe.com/c/pay/cs_test_fake");
            }

            public Task<string> CreatePortalAsync(string customerId, string returnUrl, CancellationToken ct) =>
                MissingCustomers.Contains(customerId)
                    ? throw NoSuchCustomer()
                    : Task.FromResult("https://billing.stripe.com/p/session/fake");

            public Task<StripeSubscriptionState?> GetSubscriptionAsync(string id, CancellationToken ct) =>
                Task.FromResult(Subscriptions.GetValueOrDefault(id));

            public Task<StripeCheckoutState?> GetCheckoutAsync(string id, CancellationToken ct) =>
                Task.FromResult(Checkouts.GetValueOrDefault(id));

            public Dictionary<string, string> InvoiceForPayment { get; } = new();

            public Task<StripeChargeState?> GetChargeAsync(string id, CancellationToken ct) =>
                Task.FromResult(Charges.GetValueOrDefault(id));

            public Task<string?> GetInvoiceForPaymentAsync(string paymentIntentId, CancellationToken ct) =>
                Task.FromResult(InvoiceForPayment.GetValueOrDefault(paymentIntentId));

            public Task CancelSubscriptionNowAsync(string id, CancellationToken ct)
            {
                if (FailCancel) throw new StripeException("Stripe is down");
                Cancelled.Add(id);

                // What Stripe then reports about it.
                if (Subscriptions.TryGetValue(id, out var sub))
                {
                    Subscriptions[id] = sub with { Status = "canceled", EndedAtUtc = Now };
                }

                return Task.CompletedTask;
            }
        }

        private static StripeSubscriptionState Sub(
            string id, string status, string customer = "cus_alice", string? userId = Alice,
            DateTime? periodEnd = null, bool cancelling = false, DateTime? endedAt = null, string price = MonthlyPrice,
            string? latestInvoice = null) =>
            new(id, customer, status, price, periodEnd ?? Now.AddDays(30), cancelling, endedAt, userId, latestInvoice);

        private static StripeCheckoutState PassCheckout(string id, string user = Alice, string customer = "cus_alice", string paid = "paid") =>
            new(id, "payment", "complete", paid, customer, null, user, SemesterPrice, PaymentIntentId: $"pi_{id}");

        private static StripeWebhookEvent Event(string id, string type, string? objectId, string? subscriptionId = null) =>
            new(id, type, objectId, subscriptionId);

        // ------------------------------------------------------- the webhook

        private static string EventJson(string id, string type, string objectId, bool live = false) =>
            "{\"id\":\"" + id + "\",\"object\":\"event\",\"api_version\":\"2026-12-16.endive\",\"created\":1798286400,"
            + "\"livemode\":" + (live ? "true" : "false") + ",\"type\":\"" + type + "\",\"pending_webhooks\":1,"
            + "\"data\":{\"object\":{\"id\":\"" + objectId + "\",\"object\":\"checkout.session\"}}}";

        private static string Sign(string payload, string secret = Secret)
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var signature = Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{payload}")));
            return $"t={timestamp},v1={signature}";
        }

        private static async Task<IActionResult> Deliver(Setup s, string payload, string? signature, BillingOptions? options = null)
        {
            var controller = new StripeWebhookController(s.Billing(options), NullLogger<StripeWebhookController>.Instance);
            var http = new DefaultHttpContext();
            http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(payload));
            if (signature is not null) http.Request.Headers["Stripe-Signature"] = signature;
            controller.ControllerContext = new ControllerContext { HttpContext = http };

            return await controller.Receive(CancellationToken.None);
        }

        [Fact]
        public async Task A_signed_event_is_applied()
        {
            using var s = new Setup();
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1");
            var payload = EventJson("evt_1", "checkout.session.completed", "cs_1");

            var result = await Deliver(s, payload, Sign(payload));

            Assert.IsType<OkResult>(result);
            Assert.True(s.IsPro(Alice));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("t=1,v1=deadbeef")]
        public async Task An_unsigned_or_forged_event_changes_nothing(string? signature)
        {
            using var s = new Setup();
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1");
            var payload = EventJson("evt_1", "checkout.session.completed", "cs_1");

            var result = await Deliver(s, payload, signature);

            Assert.IsType<BadRequestResult>(result);
            Assert.False(s.IsPro(Alice));
        }

        [Fact]
        public async Task An_event_signed_with_another_secret_is_refused()
        {
            using var s = new Setup();
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1");
            var payload = EventJson("evt_1", "checkout.session.completed", "cs_1");

            Assert.IsType<BadRequestResult>(await Deliver(s, payload, Sign(payload, "whsec_someone_else")));
            Assert.False(s.IsPro(Alice));
        }

        [Fact]
        public async Task A_live_event_is_accepted_but_ignored_while_live_keys_are_off()
        {
            using var s = new Setup();
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1");
            var payload = EventJson("evt_1", "checkout.session.completed", "cs_1", live: true);

            Assert.IsType<OkResult>(await Deliver(s, payload, Sign(payload)));
            Assert.False(s.IsPro(Alice));
        }

        [Fact]
        public async Task The_webhook_is_off_while_billing_is_off()
        {
            using var s = new Setup();
            var payload = EventJson("evt_1", "checkout.session.completed", "cs_1");

            Assert.IsType<NotFoundResult>(await Deliver(s, payload, Sign(payload), Options(enabled: false)));
        }

        [Fact]
        public void An_invoice_names_its_subscription_in_either_place()
        {
            var old = StripeWebhookController.Read("""
                {"id":"evt_1","type":"invoice.paid","data":{"object":{"id":"in_1","subscription":"sub_old"}}}
                """);
            var current = StripeWebhookController.Read("""
                {"id":"evt_2","type":"invoice.paid","data":{"object":{"id":"in_2","subscription":null,
                 "parent":{"type":"subscription_details","subscription_details":{"subscription":"sub_new"}}}}}
                """);

            Assert.Equal("sub_old", old!.SubscriptionId);
            Assert.Equal("sub_new", current!.SubscriptionId);
            Assert.Null(StripeWebhookController.Read("not json"));
        }

        // ------------------------------------------------- semester passes

        [Fact]
        public async Task A_repeated_event_is_applied_once()
        {
            using var s = new Setup();
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1");

            await s.Billing().HandleEventAsync(Event("evt_1", "checkout.session.completed", "cs_1"), default);
            await s.Billing().HandleEventAsync(Event("evt_1", "checkout.session.completed", "cs_1"), default);

            Assert.Equal(Now.AddDays(120), s.User(Alice).PlanExpiresAtUtc);
        }

        [Fact]
        public async Task The_success_page_and_the_webhook_together_add_one_pass()
        {
            using var s = new Setup();
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1");

            Assert.True(await s.Billing().SyncCheckoutAsync(Alice, "cs_1", default));
            await s.Billing().HandleEventAsync(Event("evt_1", "checkout.session.completed", "cs_1"), default);
            await s.Billing().HandleEventAsync(Event("evt_2", "checkout.session.async_payment_succeeded", "cs_1"), default);

            var alice = s.User(Alice);
            Assert.Equal(PlanTier.SemesterPass, alice.PlanTier);
            Assert.Equal(Now.AddDays(120), alice.PlanExpiresAtUtc);
            Assert.Single(s.Fixture.Db.SemesterPassPurchases);
        }

        // ---------------------------------------------- refunded passes

        /// <summary>Buys a pass for Alice through the webhook. The charge is "ch_{session}".</summary>
        private static async Task BuyPassAsync(Setup s, string sessionId, string eventId)
        {
            s.Stripe.Checkouts[sessionId] = PassCheckout(sessionId);
            await s.Billing().HandleEventAsync(Event(eventId, "checkout.session.completed", sessionId), default);
        }

        private static Task RefundAsync(Setup s, string sessionId, string eventId, bool full = true)
        {
            s.Stripe.Charges[$"ch_{sessionId}"] = new StripeChargeState($"ch_{sessionId}", $"pi_{sessionId}", full);
            return s.Billing().HandleEventAsync(Event(eventId, "charge.refunded", $"ch_{sessionId}"), default);
        }

        [Fact]
        public async Task A_fully_refunded_pass_ends_straight_away()
        {
            using var s = new Setup();
            await BuyPassAsync(s, "cs_1", "evt_1");

            await RefundAsync(s, "cs_1", "evt_2");

            Assert.False(s.IsPro(Alice));
            Assert.Equal(SubscriptionStatus.Expired, s.User(Alice).SubscriptionStatus);
            Assert.NotNull(s.Fixture.Db.SemesterPassPurchases.Single().RefundedAtUtc);
        }

        [Fact]
        public async Task A_partial_refund_leaves_the_pass_alone()
        {
            using var s = new Setup();
            await BuyPassAsync(s, "cs_1", "evt_1");

            await RefundAsync(s, "cs_1", "evt_2", full: false);

            Assert.True(s.IsPro(Alice));
            Assert.Equal(Now.AddDays(120), s.User(Alice).PlanExpiresAtUtc);
        }

        [Fact]
        public async Task Refunding_one_of_two_passes_takes_back_only_its_days()
        {
            using var s = new Setup();
            await BuyPassAsync(s, "cs_1", "evt_1");
            await BuyPassAsync(s, "cs_2", "evt_2");

            await RefundAsync(s, "cs_2", "evt_3");

            Assert.True(s.IsPro(Alice));
            Assert.Equal(Now.AddDays(120), s.User(Alice).PlanExpiresAtUtc);
        }

        [Fact]
        public async Task The_same_refund_takes_days_back_once()
        {
            using var s = new Setup();
            await BuyPassAsync(s, "cs_1", "evt_1");
            await BuyPassAsync(s, "cs_2", "evt_2");

            // Two different events about the same refunded charge.
            await RefundAsync(s, "cs_2", "evt_3");
            await RefundAsync(s, "cs_2", "evt_4");

            Assert.Equal(Now.AddDays(120), s.User(Alice).PlanExpiresAtUtc);
        }

        [Fact]
        public async Task A_refund_of_some_other_payment_changes_nothing()
        {
            using var s = new Setup();
            await BuyPassAsync(s, "cs_1", "evt_1");

            s.Stripe.Charges["ch_other"] = new StripeChargeState("ch_other", "pi_other", true);
            await s.Billing().HandleEventAsync(Event("evt_2", "charge.refunded", "ch_other"), default);

            Assert.True(s.IsPro(Alice));
        }

        // ---------------------------------------- refunded monthly payments

        /// <summary>Alice subscribes; her latest invoice is in_2, paid by pi_2. An older month was in_1 / pi_1.</summary>
        private static async Task SubscribeAsync(Setup s)
        {
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "active", latestInvoice: "in_2");
            s.Stripe.InvoiceForPayment["pi_1"] = "in_1";
            s.Stripe.InvoiceForPayment["pi_2"] = "in_2";
            await s.Billing().HandleEventAsync(Event("evt_sub", "customer.subscription.created", "sub_1"), default);
        }

        private static Task RefundPaymentAsync(Setup s, string paymentIntent, string eventId, bool full = true)
        {
            s.Stripe.Charges[$"ch_{paymentIntent}"] = new StripeChargeState($"ch_{paymentIntent}", paymentIntent, full, "cus_alice");
            return s.Billing().HandleEventAsync(Event(eventId, "charge.refunded", $"ch_{paymentIntent}"), default);
        }

        [Fact]
        public async Task Fully_refunding_this_months_payment_cancels_the_subscription()
        {
            using var s = new Setup();
            await SubscribeAsync(s);

            await RefundPaymentAsync(s, "pi_2", "evt_refund");

            Assert.Equal(new[] { "sub_1" }, s.Stripe.Cancelled);
            Assert.False(s.IsPro(Alice));
            Assert.Equal(SubscriptionStatus.Canceled, s.User(Alice).SubscriptionStatus);
        }

        [Fact]
        public async Task Refunding_an_older_month_leaves_the_subscription_running()
        {
            using var s = new Setup();
            await SubscribeAsync(s);

            await RefundPaymentAsync(s, "pi_1", "evt_refund");

            Assert.Empty(s.Stripe.Cancelled);
            Assert.True(s.IsPro(Alice));
        }

        [Fact]
        public async Task A_partial_refund_of_this_month_leaves_the_subscription_running()
        {
            using var s = new Setup();
            await SubscribeAsync(s);

            await RefundPaymentAsync(s, "pi_2", "evt_refund", full: false);

            Assert.Empty(s.Stripe.Cancelled);
            Assert.True(s.IsPro(Alice));
        }

        [Fact]
        public async Task Refunding_a_subscription_already_cancelled_does_not_cancel_again()
        {
            using var s = new Setup();
            await SubscribeAsync(s);
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "canceled", endedAt: Now.AddMinutes(-5), latestInvoice: "in_2");
            await s.Billing().HandleEventAsync(Event("evt_del", "customer.subscription.deleted", "sub_1"), default);

            await RefundPaymentAsync(s, "pi_2", "evt_refund");

            Assert.Empty(s.Stripe.Cancelled);
        }

        [Fact]
        public async Task A_refund_for_another_customer_cancels_nothing_of_alices()
        {
            using var s = new Setup();
            await SubscribeAsync(s);

            s.Stripe.Charges["ch_x"] = new StripeChargeState("ch_x", "pi_2", true, "cus_bob");
            await s.Billing().HandleEventAsync(Event("evt_refund", "charge.refunded", "ch_x"), default);

            Assert.Empty(s.Stripe.Cancelled);
            Assert.True(s.IsPro(Alice));
        }

        [Fact]
        public async Task Refunding_an_old_pass_does_not_touch_a_monthly_plan()
        {
            using var s = new Setup();
            await BuyPassAsync(s, "cs_1", "evt_1");

            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "active");
            await s.Billing().HandleEventAsync(Event("evt_2", "customer.subscription.created", "sub_1"), default);

            await RefundAsync(s, "cs_1", "evt_3");

            Assert.True(s.IsPro(Alice));
            Assert.Equal(PlanTier.ProMonthly, s.User(Alice).PlanTier);
            Assert.Equal(Now.AddDays(30), s.User(Alice).PlanExpiresAtUtc);
        }

        [Fact]
        public async Task A_second_pass_adds_on_to_the_first()
        {
            using var s = new Setup();
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1");
            s.Stripe.Checkouts["cs_2"] = PassCheckout("cs_2");

            await s.Billing().HandleEventAsync(Event("evt_1", "checkout.session.completed", "cs_1"), default);
            await s.Billing().HandleEventAsync(Event("evt_2", "checkout.session.completed", "cs_2"), default);

            Assert.Equal(Now.AddDays(240), s.User(Alice).PlanExpiresAtUtc);
        }

        [Fact]
        public async Task An_unpaid_checkout_grants_nothing()
        {
            using var s = new Setup();
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1", paid: "unpaid");

            await s.Billing().HandleEventAsync(Event("evt_1", "checkout.session.completed", "cs_1"), default);

            Assert.False(s.IsPro(Alice));
        }

        [Fact]
        public async Task A_checkout_for_another_price_grants_nothing()
        {
            using var s = new Setup();
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1") with { PriceId = "price_something_else" };

            await s.Billing().HandleEventAsync(Event("evt_1", "checkout.session.completed", "cs_1"), default);

            Assert.False(s.IsPro(Alice));
        }

        [Fact]
        public async Task Nobody_can_sync_someone_elses_checkout()
        {
            using var s = new Setup();
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1");

            Assert.False(await s.Billing().SyncCheckoutAsync(Bob, "cs_1", default));
            Assert.False(s.IsPro(Alice));
            Assert.False(s.IsPro(Bob));
        }

        [Fact]
        public async Task A_checkout_for_a_different_stripe_customer_is_ignored()
        {
            using var s = new Setup();
            // Names Alice, but was paid by Bob's Stripe customer.
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1", customer: "cus_bob");

            await s.Billing().HandleEventAsync(Event("evt_1", "checkout.session.completed", "cs_1"), default);

            Assert.False(s.IsPro(Alice));
        }

        // ---------------------------------------------------- subscriptions

        [Fact]
        public async Task A_subscription_follows_stripe_from_start_to_cancel()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "active");
            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.created", "sub_1"), default);

            var alice = s.User(Alice);
            Assert.True(s.IsPro(Alice));
            Assert.Equal(PlanTier.ProMonthly, alice.PlanTier);
            Assert.Equal("sub_1", alice.StripeSubscriptionId);
            Assert.Equal(Now.AddDays(30), alice.PlanExpiresAtUtc);

            // Cancelled in the portal: still Pro, but ending.
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "active", cancelling: true);
            await s.Billing().HandleEventAsync(Event("evt_2", "customer.subscription.updated", "sub_1"), default);
            Assert.True(s.IsPro(Alice));
            Assert.True(s.User(Alice).PlanCancelAtPeriodEnd);

            // The period ends.
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "canceled", endedAt: Now.AddMinutes(-1));
            await s.Billing().HandleEventAsync(Event("evt_3", "customer.subscription.deleted", "sub_1"), default);
            Assert.False(s.IsPro(Alice));
            Assert.Equal(SubscriptionStatus.Canceled, s.User(Alice).SubscriptionStatus);
        }

        [Fact]
        public async Task A_failed_renewal_keeps_pro_while_stripe_retries()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "past_due");

            await s.Billing().HandleEventAsync(Event("evt_1", "invoice.payment_failed", "in_1", subscriptionId: "sub_1"), default);

            Assert.True(s.IsPro(Alice));
            Assert.Equal(SubscriptionStatus.PastDue, s.User(Alice).SubscriptionStatus);
        }

        [Fact]
        public async Task Running_out_of_retries_ends_pro()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "unpaid");

            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.updated", "sub_1"), default);

            Assert.False(s.IsPro(Alice));
        }

        [Fact]
        public async Task An_unpaid_new_subscription_changes_nothing_yet()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "incomplete");

            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.created", "sub_1"), default);

            Assert.False(s.IsPro(Alice));
            Assert.Null(s.User(Alice).StripeSubscriptionId);
        }

        [Fact]
        public async Task An_old_subscription_ending_does_not_undo_a_new_one()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_new"] = Sub("sub_new", "active");
            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.created", "sub_new"), default);

            // A late event about a subscription Alice had before.
            s.Stripe.Subscriptions["sub_old"] = Sub("sub_old", "canceled", endedAt: Now.AddDays(-1));
            await s.Billing().HandleEventAsync(Event("evt_2", "customer.subscription.deleted", "sub_old"), default);

            Assert.True(s.IsPro(Alice));
            Assert.Equal("sub_new", s.User(Alice).StripeSubscriptionId);
        }

        [Fact]
        public async Task A_subscription_ending_does_not_take_away_a_running_pass()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "active", cancelling: true);
            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.created", "sub_1"), default);

            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1");
            await s.Billing().HandleEventAsync(Event("evt_2", "checkout.session.completed", "cs_1"), default);

            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "canceled", endedAt: Now);
            await s.Billing().HandleEventAsync(Event("evt_3", "customer.subscription.deleted", "sub_1"), default);

            var alice = s.User(Alice);
            Assert.Equal(PlanTier.SemesterPass, alice.PlanTier);
            Assert.True(s.IsPro(Alice));
        }

        [Fact]
        public async Task A_subscription_for_another_product_is_ignored()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "active", price: "price_not_ours");

            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.created", "sub_1"), default);

            Assert.False(s.IsPro(Alice));
        }

        [Fact]
        public async Task A_subscription_is_matched_by_customer_when_it_has_no_user_id()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "active", customer: "cus_bob", userId: null);

            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.created", "sub_1"), default);

            Assert.True(s.IsPro(Bob));
            Assert.False(s.IsPro(Alice));
        }

        [Fact]
        public async Task A_subscription_naming_one_user_but_paid_by_another_goes_to_the_payer()
        {
            using var s = new Setup();
            // Metadata says Alice, but the customer is Bob's: trust the customer.
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "active", customer: "cus_bob", userId: Alice);

            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.created", "sub_1"), default);

            Assert.False(s.IsPro(Alice));
            Assert.True(s.IsPro(Bob));
        }

        [Fact]
        public async Task Events_billing_does_not_use_are_recorded_and_ignored()
        {
            using var s = new Setup();

            await s.Billing().HandleEventAsync(Event("evt_1", "customer.created", "cus_x"), default);

            Assert.Single(s.Fixture.Db.ProcessedStripeEvents);
            Assert.False(s.IsPro(Alice));
        }

        // --------------------------------------------------------- checkout

        [Fact]
        public async Task Checkout_needs_a_verified_email()
        {
            using var s = new Setup();
            var alice = s.User(Alice);
            alice.EmailConfirmed = false;
            s.Fixture.Db.SaveChanges();

            var result = await s.Billing().StartCheckoutAsync(Alice, CheckoutPlan.Monthly, default);

            Assert.Equal(403, result.StatusCode);
            Assert.Equal("EmailNotVerified", result.Error!.Error);
            Assert.Empty(s.Stripe.CheckoutRequests);
        }

        [Fact]
        public async Task Checkout_is_refused_while_billing_is_off()
        {
            using var s = new Setup();

            var result = await s.Billing(Options(enabled: false)).StartCheckoutAsync(Alice, CheckoutPlan.Monthly, default);

            Assert.Equal(503, result.StatusCode);
        }

        [Fact]
        public async Task Nobody_pays_twice_for_the_same_months()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "active");
            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.created", "sub_1"), default);

            var monthly = await s.Billing().StartCheckoutAsync(Alice, CheckoutPlan.Monthly, default);
            var pass = await s.Billing().StartCheckoutAsync(Alice, CheckoutPlan.Semester, default);

            Assert.Equal(409, monthly.StatusCode);
            Assert.Equal(409, pass.StatusCode);
            Assert.Empty(s.Stripe.CheckoutRequests);
        }

        [Fact]
        public async Task A_pass_holder_can_add_a_pass_but_not_a_subscription()
        {
            using var s = new Setup();
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1");
            await s.Billing().HandleEventAsync(Event("evt_1", "checkout.session.completed", "cs_1"), default);

            Assert.Equal(409, (await s.Billing().StartCheckoutAsync(Alice, CheckoutPlan.Monthly, default)).StatusCode);
            Assert.Equal(200, (await s.Billing().StartCheckoutAsync(Alice, CheckoutPlan.Semester, default)).StatusCode);
        }

        [Fact]
        public async Task Checkout_is_tied_to_the_user_and_their_customer()
        {
            using var s = new Setup();

            var result = await s.Billing().StartCheckoutAsync(Alice, CheckoutPlan.Semester, default);

            Assert.NotNull(result.Url);
            var request = Assert.Single(s.Stripe.CheckoutRequests);
            Assert.Equal(Alice, request.UserId);
            Assert.Equal("cus_alice", request.CustomerId);
            Assert.Equal(SemesterPrice, request.PriceId);
            Assert.False(request.IsSubscription);
            Assert.Contains("{CHECKOUT_SESSION_ID}", request.SuccessUrl);

            // Starting checkout is not buying: nothing changes until Stripe says so.
            Assert.False(s.IsPro(Alice));
        }

        [Fact]
        public async Task A_first_checkout_creates_the_stripe_customer()
        {
            using var s = new Setup();
            var bob = s.User(Bob);
            bob.StripeCustomerId = null;
            s.Fixture.Db.SaveChanges();

            await s.Billing().StartCheckoutAsync(Bob, CheckoutPlan.Monthly, default);

            Assert.Equal($"cus_new_{Bob}", s.User(Bob).StripeCustomerId);
        }

        [Fact]
        public async Task Checkout_replaces_a_customer_stripe_no_longer_knows()
        {
            // A test-mode customer saved before the switch to live keys.
            using var s = new Setup();
            s.Stripe.MissingCustomers.Add("cus_alice");

            var result = await s.Billing().StartCheckoutAsync(Alice, CheckoutPlan.Monthly, default);

            Assert.NotNull(result.Url);
            Assert.Equal($"cus_new_{Alice}", s.User(Alice).StripeCustomerId);
            Assert.Equal($"cus_new_{Alice}", Assert.Single(s.Stripe.CheckoutRequests).CustomerId);
            Assert.Equal("cus_alice", Assert.Single(s.Stripe.Replaced));
        }

        [Fact]
        public async Task The_portal_forgets_a_customer_stripe_no_longer_knows()
        {
            using var s = new Setup();
            s.Stripe.MissingCustomers.Add("cus_alice");

            var result = await s.Billing().OpenPortalAsync(Alice, default);

            Assert.Equal(404, result.StatusCode);
            Assert.Null(Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTracking(s.Fixture.Db.Users).Single(u => u.Id == Alice).StripeCustomerId);
        }

        // ------------------------------------------------- account deletion

        [Fact]
        public async Task Deleting_an_account_cancels_its_subscription_first()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "active");
            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.created", "sub_1"), default);

            Assert.True(await s.Billing().CancelForAccountDeletionAsync(s.User(Alice), default));
            Assert.Equal(new[] { "sub_1" }, s.Stripe.Cancelled);
        }

        [Fact]
        public async Task If_the_subscription_cannot_be_cancelled_the_account_stays()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "active");
            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.created", "sub_1"), default);
            s.Stripe.FailCancel = true;

            Assert.False(await s.Billing().CancelForAccountDeletionAsync(s.User(Alice), default));
        }

        [Fact]
        public async Task An_account_with_nothing_running_needs_no_stripe_call()
        {
            using var s = new Setup();

            Assert.True(await s.Billing(Options(enabled: false)).CancelForAccountDeletionAsync(s.User(Alice), default));
            Assert.Empty(s.Stripe.Cancelled);
        }

        // ------------------------------------- consent and confirmations
        //
        // California's automatic renewal law: consent to the renewal terms
        // themselves before a monthly checkout, and a confirmation afterwards
        // that says how it renews and how to cancel.

        private static BillingController CheckoutController(Setup s, int? age = 20)
        {
            s.Fixture.Db.Users.Single(u => u.Id == Alice).DateOfBirth =
                age is int years ? AgePolicy.Today.AddYears(-years) : null;
            s.Fixture.Db.SaveChanges();

            return new BillingController(s.Billing(), s.Fixture.Db).AsUser(Alice);
        }

        [Theory]
        [InlineData(16)]
        [InlineData(17)]
        [InlineData(null)] // not asked yet
        public async Task A_buyer_under_18_needs_a_guardians_permission(int? age)
        {
            using var s = new Setup();

            var result = await CheckoutController(s, age).Checkout(new StartCheckoutDto { Plan = "semester" }, default);

            var refused = Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Equal("GuardianPermissionRequired", Assert.IsType<ApiErrorDto>(refused.Value).Error);
            Assert.Empty(s.Stripe.CheckoutRequests);
        }

        [Fact]
        public async Task A_guardians_permission_is_recorded_on_the_checkout()
        {
            using var s = new Setup();

            await CheckoutController(s, 17).Checkout(
                new StartCheckoutDto { Plan = "semester", HasGuardianPermission = true }, default);

            Assert.NotNull(Assert.Single(s.Stripe.CheckoutRequests).GuardianPermissionUtc);
        }

        [Fact]
        public async Task An_adult_is_not_asked_for_a_guardians_permission()
        {
            using var s = new Setup();

            await CheckoutController(s, 18).Checkout(new StartCheckoutDto { Plan = "semester" }, default);

            Assert.Null(Assert.Single(s.Stripe.CheckoutRequests).GuardianPermissionUtc);
        }

        [Fact]
        public async Task A_monthly_checkout_needs_consent_to_automatic_renewal()
        {
            using var s = new Setup();

            var result = await CheckoutController(s).Checkout(new StartCheckoutDto { Plan = "monthly" }, default);

            var refused = Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Equal("AutoRenewalConsentRequired", Assert.IsType<ApiErrorDto>(refused.Value).Error);
            Assert.Empty(s.Stripe.CheckoutRequests);
        }

        [Fact]
        public async Task Consent_to_automatic_renewal_is_recorded_on_the_checkout()
        {
            using var s = new Setup();

            await CheckoutController(s).Checkout(new StartCheckoutDto { Plan = "monthly", AgreedToAutoRenewal = true }, default);

            Assert.NotNull(Assert.Single(s.Stripe.CheckoutRequests).AutoRenewConsentUtc);
        }

        [Fact]
        public async Task A_semester_pass_needs_no_renewal_consent()
        {
            using var s = new Setup();

            await CheckoutController(s).Checkout(new StartCheckoutDto { Plan = "semester" }, default);

            Assert.Null(Assert.Single(s.Stripe.CheckoutRequests).AutoRenewConsentUtc);
        }

        [Fact]
        public async Task A_new_subscription_sends_one_confirmation_with_the_renewal_terms()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "active");

            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.created", "sub_1"), default);
            await s.Billing().HandleEventAsync(Event("evt_2", "customer.subscription.updated", "sub_1"), default);

            var mail = Assert.Single(s.Email.Sent);
            Assert.Equal("alice@example.edu", mail.ToAddress);
            Assert.Contains("renews every month until you cancel", mail.TextBody);
            Assert.Contains("Manage billing", mail.TextBody);
            Assert.Contains(BillingEmails.MonthlyPrice, mail.TextBody);
        }

        [Fact]
        public async Task A_cancelled_subscription_sends_no_confirmation()
        {
            using var s = new Setup();
            s.Stripe.Subscriptions["sub_1"] = Sub("sub_1", "incomplete_expired", endedAt: Now);

            await s.Billing().HandleEventAsync(Event("evt_1", "customer.subscription.deleted", "sub_1"), default);

            Assert.Empty(s.Email.Sent);
        }

        [Fact]
        public async Task A_pass_sends_one_confirmation_saying_it_does_not_renew()
        {
            using var s = new Setup();
            s.Stripe.Checkouts["cs_1"] = PassCheckout("cs_1");

            await s.Billing().SyncCheckoutAsync(Alice, "cs_1", default);
            await s.Billing().HandleEventAsync(Event("evt_1", "checkout.session.completed", "cs_1"), default);

            var mail = Assert.Single(s.Email.Sent);
            Assert.Contains("No automatic renewal", mail.TextBody);
        }

        // ---------------------------------------------------- startup check

        [Fact]
        public void Billing_off_needs_no_stripe_settings()
        {
            Assert.Empty(new BillingOptions { Enabled = false }.Problems());
        }

        [Fact]
        public void Billing_on_lists_every_missing_setting_by_name()
        {
            var problems = new BillingOptions { Enabled = true }.Problems();

            Assert.Contains(problems, p => p.Contains("STRIPE_SECRET_KEY"));
            Assert.Contains(problems, p => p.Contains("STRIPE_WEBHOOK_SECRET"));
            Assert.Contains(problems, p => p.Contains("STRIPE_MONTHLY_PRICE_ID"));
            Assert.Contains(problems, p => p.Contains("STRIPE_SEMESTER_PRICE_ID"));
        }

        [Fact]
        public void A_live_key_is_refused_unless_allowed_and_never_echoed()
        {
            var withLive = new BillingOptions
            {
                Enabled = true,
                SecretKey = "sk_live_DO_NOT_PRINT_ME",
                WebhookSecret = Secret,
                MonthlyPriceId = MonthlyPrice,
                SemesterPriceId = SemesterPrice
            };

            var problems = withLive.Problems();
            Assert.Contains(problems, p => p.Contains("live key"));
            Assert.DoesNotContain(problems, p => p.Contains("DO_NOT_PRINT_ME"));

            var allowed = new BillingOptions
            {
                Enabled = true,
                AllowLiveKeys = true,
                SecretKey = "sk_live_DO_NOT_PRINT_ME",
                WebhookSecret = Secret,
                MonthlyPriceId = MonthlyPrice,
                SemesterPriceId = SemesterPrice
            };
            Assert.Empty(allowed.Problems());
        }

        [Fact]
        public void A_product_id_in_place_of_a_price_id_is_caught()
        {
            var options = new BillingOptions
            {
                Enabled = true,
                SecretKey = "sk_test_x",
                WebhookSecret = Secret,
                MonthlyPriceId = "prod_123",
                SemesterPriceId = SemesterPrice
            };

            Assert.Contains(options.Problems(), p => p.Contains("STRIPE_MONTHLY_PRICE_ID"));
        }
    }
}
