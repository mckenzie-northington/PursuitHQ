namespace PursuitHQ.API.Services
{
    /// <summary>One email, already rendered.</summary>
    /// <param name="UnsubscribeUrl">
    /// A no-login link that switches this student's email off, or null for
    /// mail there is nothing to unsubscribe from.
    ///
    /// Set it on anything a student opted into - reminders, digests, message
    /// and request notifications. Leave it null on password resets, address
    /// confirmations and deletion receipts: those are sent because somebody
    /// asked for them, and offering to unsubscribe from a password reset
    /// implies a setting that should not exist.
    ///
    /// When present it does two things: it adds the List-Unsubscribe headers
    /// that Gmail and Yahoo require of bulk senders, and it puts a visible
    /// link and a postal address in the footer.
    /// </param>
    /// <param name="IdempotencyKey">
    /// Tells the provider that two requests are the same email, so one that is
    /// retried because the answer got lost is not delivered twice.
    /// </param>
    public record EmailMessage(
        string ToAddress,
        string ToName,
        string Subject,
        string HtmlBody,
        string TextBody,
        string? UnsubscribeUrl = null,
        string? IdempotencyKey = null);

    /// <summary>
    /// What happened.
    ///
    /// A result rather than an exception, because a failed send is a normal
    /// outcome here, not a bug: the caller records it against the student and
    /// carries on with everyone else's reminders rather than the whole run
    /// dying because one address bounced.
    /// </summary>
    public record EmailResult(bool Sent, string? ProviderId, string? Error)
    {
        public static EmailResult Ok(string? id) => new(true, id, null);
        public static EmailResult Failed(string error) => new(false, null, error);
    }

    public interface IEmailService
    {
        /// <summary>
        /// False when no API key or from-address is set. The settings page says
        /// so plainly rather than letting someone switch reminders on and wait.
        /// </summary>
        bool IsConfigured { get; }

        Task<EmailResult> SendAsync(EmailMessage message, CancellationToken ct = default);
    }
}
