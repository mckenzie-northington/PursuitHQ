namespace PursuitHQ.API.Models
{
    /// <summary>
    /// A Stripe webhook event already handled, so a retried or repeated
    /// delivery does nothing the second time.
    ///
    /// Also holds "checkout:{session id}" keys for Semester Pass purchases:
    /// the same paid checkout can arrive as a webhook and as the success
    /// page's sync call, and must add 120 days once, not twice.
    ///
    /// ProcessedAtUtc is a real instant (UTC, named so), like every billing
    /// timestamp - see ApplicationUser.PlanExpiresAtUtc.
    /// </summary>
    public class ProcessedStripeEvent
    {
        /// <summary>Stripe's event id (evt_...), or "checkout:{cs_...}". The primary key.</summary>
        public string Id { get; set; } = string.Empty;

        public string Type { get; set; } = string.Empty;

        public DateTime ProcessedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
