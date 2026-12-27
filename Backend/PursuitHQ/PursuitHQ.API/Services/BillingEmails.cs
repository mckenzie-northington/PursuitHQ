using System.Net;
using PursuitHQ.API.Models;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// The confirmation sent when a purchase reaches the account.
    ///
    /// Why this exists rather than leaning on Stripe's receipt: California's
    /// automatic renewal law (Bus. &amp; Prof. Code 17602) requires an
    /// acknowledgment the customer can keep, setting out the renewal terms,
    /// the cancellation policy and how to cancel. A receipt shows what was
    /// paid; it does not say "this renews every month until you cancel, and
    /// here is the button". The Semester Pass gets one too, saying plainly
    /// that it does not renew.
    ///
    /// Not opt-out mail: it is about a payment the student just made, so it
    /// carries no unsubscribe link.
    /// </summary>
    public static class BillingEmails
    {
        // Typed out here, on the pricing page and in the policies. If a price
        // changes in Stripe, change all of them together - the confirmation
        // has to state the price the student actually agreed to.
        public const string MonthlyPrice = "$9 a month";
        public const string SemesterPrice = "$29";
        public const string SupportAddress = "support@pursuit-hq.com";

        public static void SendMonthlyConfirmation(IEmailQueue? queue, BillingOptions options, ApplicationUser user)
        {
            if (queue is null || string.IsNullOrWhiteSpace(user.Email)) return;

            var renews = user.PlanExpiresAtUtc is { } end ? $"{end:MMMM d, yyyy}" : "one month from today";
            var manage = $"{options.AppUrl}/settings#plan";
            var refunds = $"{options.AppUrl}/refunds";

            var html =
                $"<p>Hi {Encode(Name(user))},</p>"
                + "<p>Your Student Pro subscription has started. Please keep this email: it sets out the terms you agreed to.</p>"
                + "<ul style=\"padding-left:20px\">"
                + $"<li><strong>Price:</strong> {MonthlyPrice}, plus any sales tax shown at checkout, charged to the payment method you used.</li>"
                + $"<li><strong>Automatic renewal:</strong> your plan renews every month until you cancel. The next renewal is on {Encode(renews)}.</li>"
                + "<li><strong>AI credits:</strong> you get the full set now, and again each time your plan renews. Unused credits don't roll over.</li>"
                + $"<li><strong>Cancelling:</strong> cancel at any time in <a href=\"{manage}\">Settings → Plan &amp; AI credits → Manage billing</a>. "
                + "You will not be charged again, and Student Pro stays active until the end of the month you have paid for.</li>"
                + $"<li><strong>Refunds:</strong> you can have a full refund within 7 days of your first purchase. See the <a href=\"{refunds}\">Refund and Cancellation Policy</a>.</li>"
                + "</ul>"
                + $"<p>Questions about billing? Email <a href=\"mailto:{SupportAddress}\">{SupportAddress}</a>.</p>";

            var text =
                $"Hi {Name(user)},\n\n"
                + "Your Student Pro subscription has started. Please keep this email: it sets out the terms you agreed to.\n\n"
                + $"Price: {MonthlyPrice}, plus any sales tax shown at checkout, charged to the payment method you used.\n"
                + $"Automatic renewal: your plan renews every month until you cancel. The next renewal is on {renews}.\n"
                + "AI credits: you get the full set now, and again each time your plan renews. Unused credits don't roll over.\n"
                + $"Cancelling: cancel at any time in Settings > Plan & AI credits > Manage billing ({manage}). "
                + "You will not be charged again, and Student Pro stays active until the end of the month you have paid for.\n"
                + $"Refunds: you can have a full refund within 7 days of your first purchase. See {refunds}.\n\n"
                + $"Questions about billing? Email {SupportAddress}.";

            Send(queue, options, user, "Your Student Pro subscription: renewal terms and how to cancel",
                "Student Pro has started", html, text);
        }

        public static void SendPassConfirmation(IEmailQueue? queue, BillingOptions options, ApplicationUser user)
        {
            if (queue is null || string.IsNullOrWhiteSpace(user.Email)) return;

            var ends = user.PlanExpiresAtUtc is { } end ? $"{end:MMMM d, yyyy}" : $"{options.SemesterPassDays} days from today";
            var refunds = $"{options.AppUrl}/refunds";

            var html =
                $"<p>Hi {Encode(Name(user))},</p>"
                + $"<p>Thanks for buying Student Pro Semester. You paid {SemesterPrice} once, plus any sales tax shown at checkout.</p>"
                + "<ul style=\"padding-left:20px\">"
                + $"<li><strong>Student Pro until:</strong> {Encode(ends)}.</li>"
                + $"<li><strong>AI credits:</strong> you get the full set now, and again every {EntitlementService.PassRefillDays} days until then. Unused credits don't roll over.</li>"
                + "<li><strong>No automatic renewal:</strong> you will not be charged again. When the pass ends, your account moves to the free plan and keeps everything you made.</li>"
                + $"<li><strong>Refunds:</strong> you can have a full refund within 7 days of your first purchase. See the <a href=\"{refunds}\">Refund and Cancellation Policy</a>.</li>"
                + "</ul>"
                + $"<p>Questions about billing? Email <a href=\"mailto:{SupportAddress}\">{SupportAddress}</a>.</p>";

            var text =
                $"Hi {Name(user)},\n\n"
                + $"Thanks for buying Student Pro Semester. You paid {SemesterPrice} once, plus any sales tax shown at checkout.\n\n"
                + $"Student Pro until: {ends}.\n"
                + $"AI credits: you get the full set now, and again every {EntitlementService.PassRefillDays} days until then. Unused credits don't roll over.\n"
                + "No automatic renewal: you will not be charged again. When the pass ends, your account moves to the free plan and keeps everything you made.\n"
                + $"Refunds: you can have a full refund within 7 days of your first purchase. See {refunds}.\n\n"
                + $"Questions about billing? Email {SupportAddress}.";

            Send(queue, options, user, "Student Pro Semester is active", "Student Pro Semester is active", html, text);
        }

        private static void Send(
            IEmailQueue queue, BillingOptions options, ApplicationUser user,
            string subject, string heading, string html, string text)
        {
            queue.Enqueue(new EmailMessage(
                user.Email!,
                $"{user.FirstName} {user.LastName}".Trim(),
                subject,
                EmailLayout.Html(heading, html, options.AppUrl, showPreferences: false),
                EmailLayout.Text(heading, text, options.AppUrl, showPreferences: false)));
        }

        private static string Name(ApplicationUser user) =>
            string.IsNullOrWhiteSpace(user.FirstName) ? "there" : user.FirstName;

        private static string Encode(string value) => WebUtility.HtmlEncode(value);
    }
}
