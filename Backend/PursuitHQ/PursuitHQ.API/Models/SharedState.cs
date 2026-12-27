namespace PursuitHQ.API.Models
{
    // What several copies of the API have to agree on.
    //
    // Each of these used to live in one process's memory, which is only right
    // while there is one process. Apart from the signing keys it is short-lived:
    // rows are deleted when used, or by the background run once they expire.

    /// <summary>
    /// How often something has happened in one time window: the rate limits
    /// that matter for security or cost. See SharedCounter.
    /// </summary>
    public class RateCounter
    {
        /// <summary>What is counted, for whom (hashed), and which window.</summary>
        public string Key { get; set; } = string.Empty;

        public int Used { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
    }

    /// <summary>
    /// A key that signs password reset and verification links. Kept for good,
    /// unlike the rest. See DataProtectionKeyStore.
    /// </summary>
    public class DataProtectionKey
    {
        public int Id { get; set; }
        public string Xml { get; set; } = string.Empty;
    }

    /// <summary>Which copy of the API is doing a background job. See JobLock.</summary>
    public class JobLease
    {
        public string Name { get; set; } = string.Empty;
        public string Owner { get; set; } = string.Empty;
        public DateTime UntilUtc { get; set; }
    }

    /// <summary>
    /// An email waiting to be sent. Deleted as soon as it has gone, so message
    /// contents do not pile up here.
    /// </summary>
    public class QueuedEmail
    {
        public long Id { get; set; }

        public string ToAddress { get; set; } = string.Empty;
        public string ToName { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string HtmlBody { get; set; } = string.Empty;
        public string TextBody { get; set; } = string.Empty;
        public string? UnsubscribeUrl { get; set; }

        public int Attempts { get; set; }

        /// <summary>
        /// Not before this. Also how a sender claims an email: it moves the time
        /// forward, and only one copy of the API can win that update.
        /// </summary>
        public DateTime NextAttemptAtUtc { get; set; }
    }

    /// <summary>
    /// A one-time link for sending a homework photo from a phone. One per
    /// student. The photo is here only until the laptop collects it. See
    /// PhoneUploads.
    /// </summary>
    public class PhoneLink
    {
        public string UserId { get; set; } = string.Empty;
        public ApplicationUser? User { get; set; }

        public string LinkId { get; set; } = string.Empty;

        /// <summary>SHA-256 of the code. The code itself is never stored.</summary>
        public string CodeHash { get; set; } = string.Empty;

        public DateTime ExpiresAtUtc { get; set; }

        public byte[]? Photo { get; set; }
        public string? ContentType { get; set; }
    }
}
