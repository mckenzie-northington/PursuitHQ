using Microsoft.Extensions.Options;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// Builds every outgoing email, so no caller has to remember the footer.
    ///
    /// Before this existed, each notifier called EmailLayout and constructed an
    /// EmailMessage itself. That worked, but it meant five places each had to
    /// remember whether their mail needed an unsubscribe link, a postal
    /// address, and the List-Unsubscribe headers that go with them - and a rule
    /// repeated in five places is a rule that eventually holds in four.
    ///
    /// There are deliberately two methods rather than one with a flag. Choosing
    /// between <see cref="Optional"/> and <see cref="Transactional"/> forces the
    /// caller to say which kind of mail this is, and the compiler will not let
    /// them send opt-in mail without supplying the user id needed to unsubscribe
    /// it. A boolean parameter would default to something, and whichever way it
    /// defaulted would eventually be wrong.
    /// </summary>
    public class EmailComposer
    {
        private readonly UnsubscribeTokens _tokens;
        private readonly EmailOptions _options;

        public EmailComposer(UnsubscribeTokens tokens, IOptions<EmailOptions> options)
        {
            _tokens = tokens;
            _options = options.Value;
        }

        /// <summary>
        /// Mail the student chose to receive: reminders, digests, message and
        /// request notifications, creation confirmations.
        ///
        /// Carries a one-click unsubscribe link, the postal address, and the
        /// List-Unsubscribe headers. Requires the user id, because an
        /// unsubscribe link that cannot say who it is for is not one.
        /// </summary>
        public EmailMessage Optional(
            string toAddress,
            string toName,
            string userId,
            string subject,
            string heading,
            string html,
            string text)
        {
            var url = UnsubscribeUrl(userId);

            return new EmailMessage(
                toAddress,
                toName,
                subject,
                EmailLayout.Html(heading, html, _options.AppUrl,
                    showPreferences: true, unsubscribeUrl: url,
                    postalAddress: _options.PostalAddress),
                EmailLayout.Text(heading, text, _options.AppUrl,
                    showPreferences: true, unsubscribeUrl: url,
                    postalAddress: _options.PostalAddress),
                UnsubscribeUrl: url);
        }

        /// <summary>
        /// Mail sent because somebody asked for it, right then: a password
        /// reset, an address confirmation, a deletion receipt.
        ///
        /// No unsubscribe link and no postal address, both on purpose. There is
        /// nothing here to unsubscribe from - offering it would advertise a
        /// setting that does not exist, and a recipient who used it would have
        /// turned off the password reset they are in the middle of.
        /// </summary>
        public EmailMessage Transactional(
            string toAddress,
            string toName,
            string subject,
            string heading,
            string html,
            string text) =>
            new(toAddress,
                toName,
                subject,
                EmailLayout.Html(heading, html, _options.AppUrl, showPreferences: false),
                EmailLayout.Text(heading, text, _options.AppUrl, showPreferences: false));

        /// <summary>
        /// Points at the API rather than the frontend, because a mail provider
        /// POSTs straight to it for one-click unsubscribe and must not be
        /// bounced through a page that renders JavaScript. A person who clicks
        /// the visible link gets a GET, which the API redirects to a
        /// confirmation page.
        /// </summary>
        private string UnsubscribeUrl(string userId) =>
            $"{_options.ApiUrl.TrimEnd('/')}/api/email/unsubscribe"
            + $"?token={Uri.EscapeDataString(_tokens.Create(userId))}";
    }
}
