namespace PursuitHQ.API.Models
{
    /// <summary>
    /// A Stripe webhook event already handled, so a retried or repeated
    /// delivery does nothing the second time.
    ///
    /// A Semester Pass being granted once is a separate matter, kept by
    /// SemesterPassPurchase's unique checkout id.
    ///
    /// ProcessedAtUtc is a real instant (UTC, named so), like every billing
    /// timestamp - see ApplicationUser.PlanExpiresAtUtc.
    /// </summary>
    public class ProcessedStripeEvent
    {
        /// <summary>Stripe's event id (evt_...). The primary key.</summary>
        public string Id { get; set; } = string.Empty;

        public string Type { get; set; } = string.Empty;

        public DateTime ProcessedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
