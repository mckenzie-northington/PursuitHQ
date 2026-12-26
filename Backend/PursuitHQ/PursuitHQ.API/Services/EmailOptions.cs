namespace PursuitHQ.API.Services
{
    public class EmailOptions
    {
        public const string SectionName = "Email";

        /// <summary>
        /// Resend API key. Server-side only, and never in appsettings.json:
        /// dotnet user-secrets set "Email:ApiKey" "re_..."
        /// </summary>
        public string ApiKey { get; set; } = string.Empty;

        /// <summary>
        /// Must be an address on a domain verified with Resend. Anything else
        /// is rejected by the provider, not by us.
        /// </summary>
        public string FromAddress { get; set; } = string.Empty;

        public string FromName { get; set; } = "PursuitHQ";

        /// <summary>
        /// Where the app lives, for links in emails. A reminder with no way back
        /// to the thing it is reminding you about is half an email.
        /// </summary>
        public string AppUrl { get; set; } = "http://localhost:3000";

        /// <summary>
        /// Where the API itself lives, for links a mail provider calls rather
        /// than a person - currently just one-click unsubscribe.
        ///
        /// Separate from AppUrl because they are different hosts in production:
        /// AppUrl is the Vercel frontend, this is the Render API. A provider
        /// POSTing an unsubscribe has to reach the endpoint directly; sending it
        /// to a Next.js page would have it POST to something that cannot act on
        /// it. Defaults to the local API so development works untouched.
        /// </summary>
        public string ApiUrl { get; set; } = "https://localhost:7136";

        public int TimeoutSeconds { get; set; } = 30;

        /// <summary>
        /// A postal address, printed in the footer of mail a student can opt
        /// out of.
        ///
        /// Why an address at all: CAN-SPAM requires a valid physical postal
        /// address in commercial email. Most of what PursuitHQ sends is
        /// arguably transactional rather than commercial - a password reset is
        /// sent because somebody asked for it - and transactional mail is
        /// exempt from that part of the rule. Rather than depending on which
        /// side of that line a deadline reminder falls, the address is printed
        /// on everything carrying an unsubscribe link and omitted from the rest.
        ///
        /// Use a PO box or a mail-forwarding address, NOT a home address. This
        /// string is printed in every reminder email, which means handing a
        /// home address to every student who signs up and to every mail
        /// provider that handles the message. Left blank, the footer simply
        /// omits it - a missing line is better than a wrong one, and better
        /// than publishing where you live.
        /// </summary>
        public string PostalAddress { get; set; } = string.Empty;

        /// <summary>
        /// Where "report a problem" messages are delivered.
        ///
        /// Separate from FromAddress because the two do different jobs: the
        /// from address has to be on a domain Resend has verified, while this
        /// is simply an inbox somebody reads. Left blank, it falls back to the
        /// from address so the feature still works rather than silently
        /// dropping reports.
        /// </summary>
        public string SupportAddress { get; set; } = string.Empty;

        /// <summary>
        /// The support inbox, or the from address if none was configured.
        /// </summary>
        public string SupportInbox =>
            string.IsNullOrWhiteSpace(SupportAddress) ? FromAddress : SupportAddress;

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(FromAddress);
    }
}
