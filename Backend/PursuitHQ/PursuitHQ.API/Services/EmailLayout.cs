using System.Net;
using System.Text;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// The shell every PursuitHQ email is rendered into.
    ///
    /// One place, so the footer cannot be forgotten. Every email these reminders
    /// send is about someone's coursework and carries assignment titles and
    /// course names, so every one of them has to say who it is from and offer a
    /// one-click way to stop them. That is not politeness - a reminder people
    /// cannot switch off is spam, whatever it is about.
    ///
    /// The footer carries two different things and they are not the same. The
    /// settings link is for somebody who wants fewer emails and is willing to
    /// sign in and choose. The unsubscribe link is for somebody who wants this
    /// to stop now, and it works with nobody signed in. Offering only the first
    /// is what makes mail providers treat a sender as not having an opt-out.
    ///
    /// Inline styles and a table-free layout on purpose: email clients strip
    /// stylesheets, and anything clever degrades into a mess in Outlook.
    /// </summary>
    public static class EmailLayout
    {
        /// <param name="showPreferences">
        /// False for mail you cannot opt out of - a password reset is sent
        /// because someone asked for it, and offering to "change what you get
        /// emailed about" underneath implies a setting that does not and should
        /// not exist. Reminders are the opposite: those must always carry it.
        /// </param>
        /// <param name="unsubscribeUrl">
        /// The no-login unsubscribe link, when there is something to
        /// unsubscribe from. "Change what you get emailed about" is a settings
        /// page behind a password; this is the one-click stop, and the two are
        /// not substitutes for each other.
        /// </param>
        /// <param name="postalAddress">
        /// Printed only alongside an unsubscribe link, since that is the mail
        /// the address exists for.
        /// </param>
        public static string Html(
            string heading, string bodyHtml, string appUrl, bool showPreferences = true,
            string? unsubscribeUrl = null, string? postalAddress = null)
        {
            var settings = $"{appUrl.TrimEnd('/')}/settings";

            var sb = new StringBuilder();

            sb.Append("<div style=\"font-family:-apple-system,Segoe UI,Roboto,Helvetica,Arial,sans-serif;")
              .Append("max-width:560px;margin:0 auto;padding:24px;color:#0f172a;line-height:1.5\">");

            sb.Append("<h1 style=\"font-size:18px;margin:0 0 16px\">")
              .Append(WebUtility.HtmlEncode(heading))
              .Append("</h1>");

            sb.Append(bodyHtml);

            sb.Append("<hr style=\"border:none;border-top:1px solid #e2e8f0;margin:28px 0 12px\">");

            sb.Append("<p style=\"font-size:12px;color:#64748b;margin:0\">")
              .Append("Sent by PursuitHQ.");

            if (showPreferences)
            {
                sb.Append(' ')
                  .Append("<a href=\"").Append(settings).Append("\" style=\"color:#4f46e5\">")
                  .Append("Change what you get emailed about</a>.");
            }

            if (!string.IsNullOrWhiteSpace(unsubscribeUrl))
            {
                sb.Append(' ')
                  .Append("<a href=\"").Append(unsubscribeUrl).Append("\" style=\"color:#4f46e5\">")
                  .Append("Unsubscribe from all PursuitHQ email</a>.");
            }

            sb.Append("</p>");

            if (!string.IsNullOrWhiteSpace(unsubscribeUrl)
                && !string.IsNullOrWhiteSpace(postalAddress))
            {
                sb.Append("<p style=\"font-size:12px;color:#94a3b8;margin:8px 0 0\">")
                  .Append(WebUtility.HtmlEncode(postalAddress))
                  .Append("</p>");
            }

            sb.Append("</div>");

            return sb.ToString();
        }

        /// <summary>
        /// The plain-text half. Not optional: some clients show it, some people
        /// prefer it, and a message with no text part is more likely to be
        /// treated as spam.
        /// </summary>
        public static string Text(
            string heading, string body, string appUrl, bool showPreferences = true,
            string? unsubscribeUrl = null, string? postalAddress = null)
        {
            var sb = new StringBuilder();

            sb.AppendLine(heading);
            sb.AppendLine(new string('-', heading.Length));
            sb.AppendLine();
            sb.AppendLine(body.Trim());
            sb.AppendLine();
            sb.AppendLine("--");
            sb.AppendLine("Sent by PursuitHQ.");

            if (showPreferences)
            {
                sb.AppendLine($"Change what you get emailed about: {appUrl.TrimEnd('/')}/settings");
            }

            if (!string.IsNullOrWhiteSpace(unsubscribeUrl))
            {
                sb.AppendLine($"Unsubscribe from all PursuitHQ email: {unsubscribeUrl}");
            }

            if (!string.IsNullOrWhiteSpace(unsubscribeUrl)
                && !string.IsNullOrWhiteSpace(postalAddress))
            {
                sb.AppendLine();
                sb.AppendLine(postalAddress);
            }

            return sb.ToString();
        }
    }
}
