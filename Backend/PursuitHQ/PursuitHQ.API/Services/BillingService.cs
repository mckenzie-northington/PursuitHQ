using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;
using PursuitHQ.API.DTOs;
using PursuitHQ.API.Models;
using Stripe;
using PlanTier = PursuitHQ.API.Models.PlanTier;
using SubscriptionStatus = PursuitHQ.API.Models.SubscriptionStatus;

namespace PursuitHQ.API.Services
{
    public enum CheckoutPlan
    {
        Monthly = 0,
        Semester = 1
    }

    /// <summary>A redirect to Stripe, or the error to show instead.</summary>
    public sealed record BillingRedirect(string? Url, int StatusCode, ApiErrorDto? Error)
    {
        public static BillingRedirect To(string url) => new(url, 200, null);
        public static BillingRedirect Fail(int status, string code, string message) => new(null, status, new ApiErrorDto(code, message));
    }

    /// <summary>
    /// The parts of a webhook event billing reads. Everything else about the
    /// object is fetched fresh from Stripe.
    /// </summary>
    public sealed record StripeWebhookEvent(string Id, string Type, string? ObjectId, string? SubscriptionId);

    public interface IBillingService
    {
        BillingOptions Options { get; }

        Task<BillingRedirect> StartCheckoutAsync(
            string userId, CheckoutPlan plan, CancellationToken ct, DateTime? autoRenewConsentUtc = null,
            DateTime? guardianPermissionUtc = null);

        Task<BillingRedirect> OpenPortalAsync(string userId, CancellationToken ct);

        /// <summary>
        /// The success page's shortcut: applies a finished checkout without
        /// waiting for its webhook (Render's free tier can take a minute to
        /// wake). Only the user who paid can sync their own session.
        /// </summary>
        Task<bool> SyncCheckoutAsync(string userId, string sessionId, CancellationToken ct);

        /// <summary>Handles one verified webhook event, once. Throws to make Stripe retry.</summary>
        Task HandleEventAsync(StripeWebhookEvent stripeEvent, CancellationToken ct);

        /// <summary>
        /// Ends any running subscription before the account is deleted, so
        /// nobody is billed for an account that no longer exists. False when
        /// that could not be done; the deletion must then stop.
        /// </summary>
        Task<bool> CancelForAccountDeletionAsync(ApplicationUser user, CancellationToken ct);
    }

    /// <summary>
    /// Stripe checkout and the webhook rules that decide who has Pro.
    ///
    /// Only this class writes the billing columns on ApplicationUser. Every
    /// time it uses UTC: plan expiries are instants agreed with Stripe, not
    /// wall-clock times (see ApplicationUser.PlanExpiresAtUtc).
    /// </summary>
    public sealed class BillingService : IBillingService
    {
        private readonly ApplicationDbContext _db;
        private readonly IStripeGateway _stripe;
        private readonly ILogger<BillingService> _logger;
        private readonly IEmailQueue? _email;

        public BillingService(
            ApplicationDbContext db,
            IStripeGateway stripe,
            BillingOptions options,
            ILogger<BillingService> logger,
            IEmailQueue? email = null)
        {
            _db = db;
            _stripe = stripe;
            Options = options;
            _logger = logger;
            _email = email;
        }

        public BillingOptions Options { get; }

        /// <summary>Overridable so tests can move the clock.</summary>
        public DateTime UtcNow { get; set; } = default;

        private DateTime Now => UtcNow == default ? DateTime.UtcNow : UtcNow;

        // ------------------------------------------------------------ checkout

        public async Task<BillingRedirect> StartCheckoutAsync(
            string userId, CheckoutPlan plan, CancellationToken ct, DateTime? autoRenewConsentUtc = null,
            DateTime? guardianPermissionUtc = null)
        {
            if (!Options.Enabled) return Disabled();

            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (user is null) return BillingRedirect.Fail(404, "NotFound", "Account not found.");

            // The receipt and any problem with the payment go to this address,
            // and it is how the account is recovered. It has to be real.
            if (!user.EmailConfirmed)
            {
                return BillingRedirect.Fail(403, "EmailNotVerified",
                    "Verify your email address before upgrading. Check your inbox, or resend the email from Settings.");
            }

            var now = Now;
            var monthlyRunning = user.PlanTier == PlanTier.ProMonthly
                                 && user.SubscriptionStatus is SubscriptionStatus.Active or SubscriptionStatus.PastDue;
            var passRunning = user.PlanTier == PlanTier.SemesterPass && PassActive(user, now);

            if (plan == CheckoutPlan.Monthly)
            {
                if (monthlyRunning)
                {
                    return BillingRedirect.Fail(409, "AlreadySubscribed",
                        "You already have Student Pro. Manage it from Settings → Plan & AI credits.");
                }

                if (passRunning)
                {
                    return BillingRedirect.Fail(409, "PassActive",
                        $"Student Pro Semester runs until {user.PlanExpiresAtUtc:MMMM d, yyyy}. You can subscribe monthly once it ends.");
                }
            }
            else if (monthlyRunning && !user.PlanCancelAtPeriodEnd)
            {
                return BillingRedirect.Fail(409, "AlreadySubscribed",
                    "You already pay monthly for Student Pro. Cancel it in Manage billing first if you'd rather have Student Pro Semester.");
            }

            try
            {
                if (string.IsNullOrEmpty(user.StripeCustomerId))
                {
                    user.StripeCustomerId = await _stripe.CreateCustomerAsync(
                        user.Id, user.Email ?? string.Empty, $"{user.FirstName} {user.LastName}".Trim(), ct);
                    await _db.SaveChangesAsync(ct);
                }

                CheckoutRequest Request() => new(
                    user.StripeCustomerId,
                    user.Id,
                    plan == CheckoutPlan.Monthly ? Options.MonthlyPriceId : Options.SemesterPriceId,
                    IsSubscription: plan == CheckoutPlan.Monthly,
                    Plan: plan == CheckoutPlan.Monthly ? "monthly" : "semester",
                    SuccessUrl: $"{Options.AppUrl}/billing/success?session_id={{CHECKOUT_SESSION_ID}}",
                    CancelUrl: $"{Options.AppUrl}/pricing?canceled=1",
                    Options.TaxMode,
                    autoRenewConsentUtc,
                    guardianPermissionUtc);

                try
                {
                    return BillingRedirect.To(await _stripe.CreateCheckoutAsync(Request(), ct));
                }
                catch (StripeException e) when (IsMissingCustomer(e))
                {
                    // The saved customer belongs to the other Stripe mode
                    // (test, before the switch to live) or was deleted in the
                    // dashboard. Give the user a new one and try once more.
                    var stale = user.StripeCustomerId;
                    _logger.LogWarning("Stripe no longer knows customer {CustomerId} of user {UserId}; creating a new one.",
                        stale, user.Id);

                    user.StripeCustomerId = await _stripe.CreateCustomerAsync(
                        user.Id, user.Email ?? string.Empty, $"{user.FirstName} {user.LastName}".Trim(), ct, replacing: stale);
                    await _db.SaveChangesAsync(ct);

                    return BillingRedirect.To(await _stripe.CreateCheckoutAsync(Request(), ct));
                }
            }
            catch (StripeException e)
            {
                _logger.LogError(e, "Stripe checkout failed for user {UserId}: {Code}", userId, e.StripeError?.Code);
                return Unavailable();
            }
        }

        public async Task<BillingRedirect> OpenPortalAsync(string userId, CancellationToken ct)
        {
            if (!Options.Enabled) return Disabled();

            var customerId = await _db.Users
                .Where(u => u.Id == userId)
                .Select(u => u.StripeCustomerId)
                .FirstOrDefaultAsync(ct);

            if (string.IsNullOrEmpty(customerId))
            {
                return BillingRedirect.Fail(404, "NoBillingAccount", "You haven't bought anything yet, so there's nothing to manage.");
            }

            try
            {
                return BillingRedirect.To(await _stripe.CreatePortalAsync(customerId, $"{Options.AppUrl}/settings#plan", ct));
            }
            catch (StripeException e) when (IsMissingCustomer(e))
            {
                // Nothing of this customer is left to manage (see checkout).
                // Forget it, so the next purchase starts a fresh one.
                await _db.Users.Where(u => u.Id == userId && u.StripeCustomerId == customerId)
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.StripeCustomerId, (string?)null), ct);

                return BillingRedirect.Fail(404, "NoBillingAccount", "You haven't bought anything yet, so there's nothing to manage.");
            }
            catch (StripeException e)
            {
                _logger.LogError(e, "Stripe portal failed for user {UserId}: {Code}", userId, e.StripeError?.Code);
                return Unavailable();
            }
        }

        /// <summary>Stripe says the customer in the request does not exist (in this mode).</summary>
        private static bool IsMissingCustomer(StripeException e) =>
            e.StripeError?.Code == "resource_missing" && e.StripeError.Param == "customer";

        public async Task<bool> SyncCheckoutAsync(string userId, string sessionId, CancellationToken ct)
        {
            if (!Options.Enabled) return false;

            var checkout = await _stripe.GetCheckoutAsync(sessionId, ct);
            if (checkout is null || checkout.ClientReferenceId != userId) return false;

            var applied = await ApplyCheckoutAsync(checkout, ct);
            await _db.SaveChangesAsync(ct);

            return applied;
        }

        // ------------------------------------------------------------ webhooks

        public async Task HandleEventAsync(StripeWebhookEvent stripeEvent, CancellationToken ct)
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            if (await _db.ProcessedStripeEvents.AnyAsync(e => e.Id == stripeEvent.Id, ct))
            {
                return;
            }

            switch (stripeEvent.Type)
            {
                case "checkout.session.completed":
                case "checkout.session.async_payment_succeeded":
                    if (stripeEvent.ObjectId is { } sessionId
                        && await _stripe.GetCheckoutAsync(sessionId, ct) is { } checkout)
                    {
                        await ApplyCheckoutAsync(checkout, ct);
                    }
                    break;

                case "customer.subscription.created":
                case "customer.subscription.updated":
                case "customer.subscription.deleted":
                case "customer.subscription.paused":
                case "customer.subscription.resumed":
                    await SyncSubscriptionAsync(stripeEvent.ObjectId, ct);
                    break;

                // A refund. Only a full refund changes anything: of a
                // Semester Pass, its days come off; of a subscription's latest
                // payment, the subscription is cancelled now.
                case "charge.refunded":
                    if (stripeEvent.ObjectId is { } chargeId
                        && await _stripe.GetChargeAsync(chargeId, ct) is { } charge)
                    {
                        await ApplyRefundAsync(charge, ct);
                    }
                    break;

                // A renewal or a failed card. The subscription events usually
                // say the same thing; this covers one arriving without them.
                case "invoice.paid":
                case "invoice.payment_failed":
                    await SyncSubscriptionAsync(stripeEvent.SubscriptionId, ct);
                    break;
            }

            _db.ProcessedStripeEvents.Add(new ProcessedStripeEvent
            {
                Id = stripeEvent.Id,
                Type = stripeEvent.Type,
                ProcessedAtUtc = Now
            });

            try
            {
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch (DbUpdateException)
            {
                await tx.RollbackAsync(CancellationToken.None);

                // The same event delivered twice at once and the other one
                // won: nothing to do. Anything else goes back to Stripe as a
                // failure, and Stripe retries.
                if (!await AlreadyProcessedAsync(stripeEvent.Id)) throw;
            }
        }

        private async Task<bool> AlreadyProcessedAsync(string eventId)
        {
            _db.ChangeTracker.Clear();
            return await _db.ProcessedStripeEvents.AsNoTracking().AnyAsync(e => e.Id == eventId);
        }

        private async Task SyncSubscriptionAsync(string? subscriptionId, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(subscriptionId)) return;

            var subscription = await _stripe.GetSubscriptionAsync(subscriptionId, ct);
            if (subscription is not null) await ApplySubscriptionAsync(subscription, null, ct);
        }

        /// <summary>Not saved here: the caller saves, with the event record.</summary>
        private async Task<bool> ApplyCheckoutAsync(StripeCheckoutState checkout, CancellationToken ct)
        {
            if (checkout.Status != "complete") return false;

            var user = checkout.ClientReferenceId is null
                ? null
                : await _db.Users.FirstOrDefaultAsync(u => u.Id == checkout.ClientReferenceId, ct);

            if (user is null)
            {
                _logger.LogWarning("Checkout {SessionId} names no known user.", checkout.Id);
                return false;
            }

            if (!SameCustomer(user, checkout.CustomerId))
            {
                _logger.LogWarning("Checkout {SessionId} is for a different Stripe customer than user {UserId}.", checkout.Id, user.Id);
                return false;
            }

            user.StripeCustomerId ??= checkout.CustomerId;

            if (checkout.Mode == "subscription")
            {
                if (checkout.SubscriptionId is null) return false;

                var subscription = await _stripe.GetSubscriptionAsync(checkout.SubscriptionId, ct);
                return subscription is not null && await ApplySubscriptionAsync(subscription, user, ct);
            }

            if (checkout.Mode != "payment" || checkout.PaymentStatus != "paid") return false;
            if (checkout.PriceId != Options.SemesterPriceId)
            {
                _logger.LogWarning("Checkout {SessionId} is not for the Semester Pass price; ignored.", checkout.Id);
                return false;
            }

            // Webhook and success page can both bring the same paid checkout.
            if (await _db.SemesterPassPurchases.AnyAsync(p => p.CheckoutSessionId == checkout.Id, ct)
                || _db.SemesterPassPurchases.Local.Any(p => p.CheckoutSessionId == checkout.Id))
            {
                return true;
            }

            var now = Now;

            // A second pass bought before the first ends adds on to it,
            // rather than throwing away the days already paid for.
            var start = user.PlanTier == PlanTier.SemesterPass && PassActive(user, now)
                ? DateTime.SpecifyKind(user.PlanExpiresAtUtc!.Value, DateTimeKind.Utc)
                : now;

            user.PlanTier = PlanTier.SemesterPass;
            user.SubscriptionStatus = SubscriptionStatus.Active;
            user.PlanExpiresAtUtc = start.AddDays(Options.SemesterPassDays);
            user.PlanCancelAtPeriodEnd = false;

            _db.SemesterPassPurchases.Add(new SemesterPassPurchase
            {
                UserId = user.Id,
                CheckoutSessionId = checkout.Id,
                PaymentIntentId = checkout.PaymentIntentId,
                DaysGranted = Options.SemesterPassDays,
                PurchasedAtUtc = now
            });

            BillingEmails.SendPassConfirmation(_email, Options, user);

            return true;
        }

        /// <summary>
        /// Takes back the days a fully refunded Semester Pass added. Not saved
        /// here.
        ///
        /// Only that purchase's days come off, so a second pass bought on top
        /// keeps its own. If nothing is left, the pass ends now. A refund that
        /// is not for a pass, or only part of the payment, changes nothing.
        /// </summary>
        private async Task ApplyRefundAsync(StripeChargeState charge, CancellationToken ct)
        {
            if (!charge.Refunded || string.IsNullOrEmpty(charge.PaymentIntentId)) return;

            var purchase = await _db.SemesterPassPurchases
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.PaymentIntentId == charge.PaymentIntentId, ct);

            if (purchase is null)
            {
                await CancelRefundedSubscriptionAsync(charge, ct);
                return;
            }

            if (purchase.User is not { } user || purchase.RefundedAtUtc is not null) return;

            var now = Now;
            purchase.RefundedAtUtc = now;

            // A pass that is already over, or replaced by a monthly plan,
            // has nothing left to take back.
            if (user.PlanTier != PlanTier.SemesterPass || user.PlanExpiresAtUtc is null) return;

            var remaining = DateTime.SpecifyKind(user.PlanExpiresAtUtc.Value, DateTimeKind.Utc)
                .AddDays(-purchase.DaysGranted);

            if (remaining > now)
            {
                user.PlanExpiresAtUtc = remaining;
            }
            else
            {
                user.PlanExpiresAtUtc = now;
                user.SubscriptionStatus = SubscriptionStatus.Expired;
            }

            _logger.LogInformation("Semester Pass {SessionId} refunded; {Days} days removed from user {UserId}.",
                purchase.CheckoutSessionId, purchase.DaysGranted, user.Id);
        }

        /// <summary>
        /// A full refund of the payment for the month a subscription is in
        /// now: cancel the subscription straight away, so the refunded month
        /// is not still Pro and nothing renews. Not saved here.
        ///
        /// Only the latest payment counts. Refunding an older month - a
        /// goodwill refund, or one of a double charge - leaves a running
        /// subscription running.
        /// </summary>
        private async Task CancelRefundedSubscriptionAsync(StripeChargeState charge, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(charge.CustomerId)) return;

            var user = await _db.Users.FirstOrDefaultAsync(u => u.StripeCustomerId == charge.CustomerId, ct);
            if (user?.StripeSubscriptionId is not { } subscriptionId) return;

            if (user.PlanTier != PlanTier.ProMonthly
                || user.SubscriptionStatus is not (SubscriptionStatus.Active or SubscriptionStatus.PastDue))
            {
                return;
            }

            var subscription = await _stripe.GetSubscriptionAsync(subscriptionId, ct);
            if (subscription is null || subscription.Status is not ("active" or "trialing" or "past_due")) return;

            var invoiceId = await _stripe.GetInvoiceForPaymentAsync(charge.PaymentIntentId!, ct);
            if (invoiceId is null || invoiceId != subscription.LatestInvoiceId) return;

            await _stripe.CancelSubscriptionNowAsync(subscriptionId, ct);

            // Stripe's word on how it ended, rather than assuming. Its own
            // customer.subscription.deleted event follows and agrees.
            if (await _stripe.GetSubscriptionAsync(subscriptionId, ct) is { } ended)
            {
                await ApplySubscriptionAsync(ended, user, ct);
            }

            _logger.LogInformation("Latest payment of subscription {SubscriptionId} refunded; cancelled for user {UserId}.",
                subscriptionId, user.Id);
        }

        /// <summary>
        /// Copies a subscription's current state onto its user. Not saved here.
        ///
        /// Stripe's word is final for the subscription it describes, with two
        /// exceptions that stop an old subscription undoing a newer purchase:
        /// a different subscription than the one on file, and a Semester Pass
        /// still running, are only replaced by a subscription that is paying.
        /// </summary>
        private async Task<bool> ApplySubscriptionAsync(
            StripeSubscriptionState subscription, ApplicationUser? user, CancellationToken ct)
        {
            if (subscription.PriceId != Options.MonthlyPriceId)
            {
                _logger.LogInformation("Subscription {SubscriptionId} is not the Student Pro price; ignored.", subscription.Id);
                return false;
            }

            user ??= await FindUserAsync(subscription, ct);
            if (user is null)
            {
                _logger.LogWarning("Subscription {SubscriptionId} names no known user.", subscription.Id);
                return false;
            }

            // Created but not paid yet (a card needing 3-D Secure, say). The
            // next event says how that ended.
            if (subscription.Status == "incomplete") return false;

            var (status, expiry) = subscription.Status switch
            {
                "active" or "trialing" => (SubscriptionStatus.Active, subscription.CurrentPeriodEndUtc),
                "past_due" => (SubscriptionStatus.PastDue, subscription.CurrentPeriodEndUtc),
                "canceled" or "incomplete_expired" => (SubscriptionStatus.Canceled, subscription.EndedAtUtc ?? Now),
                _ => (SubscriptionStatus.Expired, subscription.EndedAtUtc ?? Now)   // unpaid, paused
            };

            var paying = status is SubscriptionStatus.Active or SubscriptionStatus.PastDue;

            if (!paying)
            {
                if (user.StripeSubscriptionId is not null && user.StripeSubscriptionId != subscription.Id) return false;
                if (user.PlanTier == PlanTier.SemesterPass && PassActive(user, Now)) return false;
            }

            // The first time this subscription reaches the account, whether
            // by webhook or by the success page.
            var started = paying && user.StripeSubscriptionId != subscription.Id;

            user.StripeCustomerId ??= subscription.CustomerId;
            user.StripeSubscriptionId = subscription.Id;
            user.PlanTier = PlanTier.ProMonthly;
            user.SubscriptionStatus = status;
            user.PlanExpiresAtUtc = expiry;
            user.PlanCancelAtPeriodEnd = paying && subscription.Cancelling;

            if (started) BillingEmails.SendMonthlyConfirmation(_email, Options, user);

            return true;
        }

        private async Task<ApplicationUser?> FindUserAsync(StripeSubscriptionState subscription, CancellationToken ct)
        {
            if (subscription.UserId is { } userId)
            {
                var byId = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
                if (byId is not null && SameCustomer(byId, subscription.CustomerId)) return byId;
            }

            return await _db.Users.FirstOrDefaultAsync(u => u.StripeCustomerId == subscription.CustomerId, ct);
        }

        // ------------------------------------------------------ account delete

        public async Task<bool> CancelForAccountDeletionAsync(ApplicationUser user, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(user.StripeSubscriptionId)) return true;

            var mightCharge = user.SubscriptionStatus is SubscriptionStatus.Active or SubscriptionStatus.PastDue;
            if (!mightCharge) return true;

            // A running subscription with billing switched off on this server:
            // it cannot be cancelled from here, so the account must not go yet.
            if (!Options.Enabled) return false;

            try
            {
                var current = await _stripe.GetSubscriptionAsync(user.StripeSubscriptionId, ct);
                if (current is null || current.Status is "canceled" or "incomplete_expired") return true;

                await _stripe.CancelSubscriptionNowAsync(user.StripeSubscriptionId, ct);
                return true;
            }
            catch (StripeException e)
            {
                _logger.LogError(e, "Could not cancel subscription for deleted account {UserId}: {Code}", user.Id, e.StripeError?.Code);
                return false;
            }
        }

        // ------------------------------------------------------------- helpers

        private static bool PassActive(ApplicationUser user, DateTime now) =>
            user.PlanExpiresAtUtc is { } expiry
            && DateTime.SpecifyKind(expiry, DateTimeKind.Utc) > now
            && user.SubscriptionStatus == SubscriptionStatus.Active;

        private static bool SameCustomer(ApplicationUser user, string? customerId) =>
            string.IsNullOrEmpty(user.StripeCustomerId) || customerId is null || user.StripeCustomerId == customerId;

        private static BillingRedirect Disabled() =>
            BillingRedirect.Fail(503, "BillingDisabled", "Upgrades aren't available yet.");

        private static BillingRedirect Unavailable() =>
            BillingRedirect.Fail(502, "BillingUnavailable", "Couldn't reach the payment provider. Nothing was charged. Try again in a minute.");
    }
}
