using Stripe;

namespace PursuitHQ.API.Services
{
    /// <summary>A subscription as Stripe reports it now. Only what billing needs.</summary>
    public sealed record StripeSubscriptionState(
        string Id,
        string CustomerId,
        string Status,
        string? PriceId,
        DateTime? CurrentPeriodEndUtc,
        bool Cancelling,
        DateTime? EndedAtUtc,
        string? UserId,
        string? LatestInvoiceId = null);

    /// <summary>A Checkout Session as Stripe reports it now.</summary>
    public sealed record StripeCheckoutState(
        string Id,
        string Mode,
        string Status,
        string PaymentStatus,
        string? CustomerId,
        string? SubscriptionId,
        string? ClientReferenceId,
        string? PriceId,
        string? PaymentIntentId = null);

    /// <summary>A charge as Stripe reports it now. Refunded means refunded in full.</summary>
    public sealed record StripeChargeState(string Id, string? PaymentIntentId, bool Refunded, string? CustomerId = null);

    public sealed record CheckoutRequest(
        string CustomerId,
        string UserId,
        string PriceId,
        bool IsSubscription,
        string Plan,
        string SuccessUrl,
        string CancelUrl,
        BillingTaxMode TaxMode,
        DateTime? AutoRenewConsentUtc = null,
        DateTime? GuardianPermissionUtc = null);

    /// <summary>
    /// Every call PursuitHQ makes to Stripe, behind one interface so tests can
    /// stand in for Stripe without a network or a key.
    ///
    /// Webhook handling never trusts the event body for state: it takes the id
    /// from the event and asks Stripe here for the object as it is now. That
    /// makes out-of-order and repeated events harmless, and does not depend on
    /// the event payload matching this library's API version.
    /// </summary>
    public interface IStripeGateway
    {
        /// <summary>
        /// replacing: the saved customer id this one replaces, when Stripe no
        /// longer knows it. Gives the new customer its own idempotency key.
        /// </summary>
        Task<string> CreateCustomerAsync(string userId, string email, string name, CancellationToken ct, string? replacing = null);

        /// <summary>The URL of the hosted checkout page.</summary>
        Task<string> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct);

        /// <summary>The URL of the customer portal (cards, invoices, cancelling).</summary>
        Task<string> CreatePortalAsync(string customerId, string returnUrl, CancellationToken ct);

        /// <summary>Null when Stripe has no such subscription.</summary>
        Task<StripeSubscriptionState?> GetSubscriptionAsync(string subscriptionId, CancellationToken ct);

        /// <summary>Null when Stripe has no such session.</summary>
        Task<StripeCheckoutState?> GetCheckoutAsync(string sessionId, CancellationToken ct);

        /// <summary>Null when Stripe has no such charge.</summary>
        Task<StripeChargeState?> GetChargeAsync(string chargeId, CancellationToken ct);

        /// <summary>The invoice a payment paid, or null when it paid no invoice (a Semester Pass).</summary>
        Task<string?> GetInvoiceForPaymentAsync(string paymentIntentId, CancellationToken ct);

        /// <summary>Ends a subscription now, with no further charges.</summary>
        Task CancelSubscriptionNowAsync(string subscriptionId, CancellationToken ct);
    }

    public sealed class StripeGateway : IStripeGateway
    {
        private readonly StripeClient _client;

        public StripeGateway(BillingOptions options)
        {
            // The API version is the one this Stripe.net release is pinned to
            // (StripeConfiguration.ApiVersion); it is not set here on purpose,
            // so the code and the version it was written against move together.
            _client = new StripeClient(options.SecretKey);
        }

        public async Task<string> CreateCustomerAsync(string userId, string email, string name, CancellationToken ct, string? replacing = null)
        {
            var customer = await new CustomerService(_client).CreateAsync(new CustomerCreateOptions
            {
                Email = email,
                Name = name,
                Metadata = new Dictionary<string, string> { ["userId"] = userId }
            },
            // One customer per user even if two checkouts start at once. A
            // replacement needs a key of its own, or Stripe would hand back
            // the customer it no longer recognises.
            new RequestOptions
            {
                IdempotencyKey = replacing is null ? $"customer-{userId}" : $"customer-{userId}-replaces-{replacing}"
            },
            ct);

            return customer.Id;
        }

        public async Task<string> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct)
        {
            var metadata = new Dictionary<string, string>
            {
                ["userId"] = request.UserId,
                ["plan"] = request.Plan
            };

            // The record of consent to automatic renewal, kept on the
            // subscription in Stripe for as long as Stripe keeps it.
            if (request.AutoRenewConsentUtc is { } consented)
            {
                metadata["autoRenewConsentUtc"] = consented.ToString("O");
            }

            // Likewise when a buyer under 18 confirmed a parent's permission.
            if (request.GuardianPermissionUtc is { } permitted)
            {
                metadata["guardianPermissionUtc"] = permitted.ToString("O");
            }

            var options = new Stripe.Checkout.SessionCreateOptions
            {
                Mode = request.IsSubscription ? "subscription" : "payment",
                Customer = request.CustomerId,
                ClientReferenceId = request.UserId,
                LineItems = new List<Stripe.Checkout.SessionLineItemOptions>
                {
                    new() { Price = request.PriceId, Quantity = 1 }
                },
                Metadata = metadata,
                SuccessUrl = request.SuccessUrl,
                CancelUrl = request.CancelUrl,
                BillingAddressCollection = "auto"
            };

            if (request.IsSubscription)
            {
                // On the subscription itself, so every later subscription
                // event can be tied back to the user without the session.
                options.SubscriptionData = new Stripe.Checkout.SessionSubscriptionDataOptions
                {
                    Metadata = new Dictionary<string, string>(metadata)
                };
            }
            else
            {
                options.PaymentIntentData = new Stripe.Checkout.SessionPaymentIntentDataOptions
                {
                    Metadata = new Dictionary<string, string>(metadata)
                };
            }

            switch (request.TaxMode)
            {
                case BillingTaxMode.StripeTax:
                    options.AutomaticTax = new Stripe.Checkout.SessionAutomaticTaxOptions { Enabled = true };
                    // Automatic tax needs an address; let checkout save the
                    // one typed in onto the existing customer.
                    options.CustomerUpdate = new Stripe.Checkout.SessionCustomerUpdateOptions
                    {
                        Address = "auto",
                        Name = "auto"
                    };
                    break;

                case BillingTaxMode.ManagedPayments:
                    options.ManagedPayments = new Stripe.Checkout.SessionManagedPaymentsOptions { Enabled = true };
                    break;
            }

            var session = await new Stripe.Checkout.SessionService(_client).CreateAsync(options, null, ct);
            return session.Url;
        }

        public async Task<string> CreatePortalAsync(string customerId, string returnUrl, CancellationToken ct)
        {
            var session = await new Stripe.BillingPortal.SessionService(_client).CreateAsync(
                new Stripe.BillingPortal.SessionCreateOptions { Customer = customerId, ReturnUrl = returnUrl },
                null, ct);

            return session.Url;
        }

        public async Task<StripeSubscriptionState?> GetSubscriptionAsync(string subscriptionId, CancellationToken ct)
        {
            Subscription sub;
            try
            {
                sub = await new SubscriptionService(_client).GetAsync(subscriptionId, null, null, ct);
            }
            catch (StripeException e) when (e.StripeError?.Code == "resource_missing")
            {
                return null;
            }

            var item = sub.Items?.Data?.FirstOrDefault();
            sub.Metadata.TryGetValue("userId", out var userId);

            return new StripeSubscriptionState(
                sub.Id,
                sub.CustomerId,
                sub.Status,
                item?.Price?.Id,
                item is null ? null : AsUtc(item.CurrentPeriodEnd),
                sub.CancelAtPeriodEnd || sub.CancelAt is not null,
                sub.EndedAt is { } ended ? AsUtc(ended) : null,
                userId,
                sub.LatestInvoiceId);
        }

        public async Task<StripeCheckoutState?> GetCheckoutAsync(string sessionId, CancellationToken ct)
        {
            Stripe.Checkout.Session session;
            try
            {
                session = await new Stripe.Checkout.SessionService(_client).GetAsync(
                    sessionId,
                    new Stripe.Checkout.SessionGetOptions { Expand = new List<string> { "line_items" } },
                    null, ct);
            }
            catch (StripeException e) when (e.StripeError?.Code == "resource_missing")
            {
                return null;
            }

            return new StripeCheckoutState(
                session.Id,
                session.Mode,
                session.Status,
                session.PaymentStatus,
                session.CustomerId,
                session.SubscriptionId,
                session.ClientReferenceId,
                session.LineItems?.Data?.FirstOrDefault()?.Price?.Id,
                session.PaymentIntentId);
        }

        public async Task<StripeChargeState?> GetChargeAsync(string chargeId, CancellationToken ct)
        {
            try
            {
                var charge = await new ChargeService(_client).GetAsync(chargeId, null, null, ct);
                return new StripeChargeState(charge.Id, charge.PaymentIntentId, charge.Refunded, charge.CustomerId);
            }
            catch (StripeException e) when (e.StripeError?.Code == "resource_missing")
            {
                return null;
            }
        }

        public async Task<string?> GetInvoiceForPaymentAsync(string paymentIntentId, CancellationToken ct)
        {
            var payments = await new InvoicePaymentService(_client).ListAsync(new InvoicePaymentListOptions
            {
                Payment = new InvoicePaymentPaymentOptions { Type = "payment_intent", PaymentIntent = paymentIntentId },
                Limit = 1
            }, null, ct);

            return payments.Data.FirstOrDefault()?.InvoiceId;
        }

        public Task CancelSubscriptionNowAsync(string subscriptionId, CancellationToken ct) =>
            new SubscriptionService(_client).CancelAsync(subscriptionId, null, null, ct);

        // Stripe.net hands back UTC already; stamped so it is never mistaken
        // for a wall-clock time.
        private static DateTime AsUtc(DateTime value) =>
            value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }
}

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// Used while Billing:Enabled is off. BillingService checks the flag
    /// first, so reaching this is a bug - hence the exception, not a quiet
    /// default.
    /// </summary>
    public sealed class DisabledStripeGateway : IStripeGateway
    {
        private static InvalidOperationException Off() => new("Billing is disabled; Stripe was called anyway.");

        public Task<string> CreateCustomerAsync(string userId, string email, string name, CancellationToken ct, string? replacing = null) => throw Off();
        public Task<string> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct) => throw Off();
        public Task<string> CreatePortalAsync(string customerId, string returnUrl, CancellationToken ct) => throw Off();
        public Task<StripeSubscriptionState?> GetSubscriptionAsync(string subscriptionId, CancellationToken ct) => throw Off();
        public Task<StripeCheckoutState?> GetCheckoutAsync(string sessionId, CancellationToken ct) => throw Off();
        public Task<StripeChargeState?> GetChargeAsync(string chargeId, CancellationToken ct) => throw Off();
        public Task<string?> GetInvoiceForPaymentAsync(string paymentIntentId, CancellationToken ct) => throw Off();
        public Task CancelSubscriptionNowAsync(string subscriptionId, CancellationToken ct) => throw Off();
    }
}
