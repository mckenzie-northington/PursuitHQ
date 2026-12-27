namespace PursuitHQ.API.Models
{
    /// <summary>
    /// One paid Semester Pass: which checkout bought it, which payment paid
    /// for it, and how many days it added.
    ///
    /// Kept so a refund can be undone exactly. When Stripe says a payment was
    /// refunded in full, the days that purchase added come off the pass - and
    /// only those, so a second pass bought on top keeps its own days. The
    /// unique checkout id is also what stops the same purchase being granted
    /// twice (webhook and success page can both bring it).
    ///
    /// Timestamps are real instants in UTC, like every billing timestamp - see
    /// ApplicationUser.PlanExpiresAtUtc.
    /// </summary>
    public class SemesterPassPurchase
    {
        public int Id { get; set; }

        public string UserId { get; set; } = string.Empty;
        public ApplicationUser? User { get; set; }

        /// <summary>Stripe Checkout Session id (cs_...). Unique.</summary>
        public string CheckoutSessionId { get; set; } = string.Empty;

        /// <summary>Stripe PaymentIntent id (pi_...). How a refunded charge finds its purchase.</summary>
        public string? PaymentIntentId { get; set; }

        public int DaysGranted { get; set; }

        public DateTime PurchasedAtUtc { get; set; }

        /// <summary>Set when a full refund took the days back. Null while the purchase stands.</summary>
        public DateTime? RefundedAtUtc { get; set; }
    }
}
