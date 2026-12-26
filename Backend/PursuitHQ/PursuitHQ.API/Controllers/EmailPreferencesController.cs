using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PursuitHQ.API.Data;
using PursuitHQ.API.Services;

namespace PursuitHQ.API.Controllers
{
    /// <summary>
    /// The unsubscribe link at the bottom of every reminder email.
    ///
    /// Deliberately NOT derived from ApiControllerBase. Every other controller
    /// in PursuitHQ inherits [Authorize] from that base class, which is exactly
    /// right everywhere else and exactly wrong here: this endpoint exists to be
    /// reached by somebody who is not signed in, and by a mail provider acting
    /// on their behalf. The authorisation it uses instead is the signature in
    /// the token, which proves the link came from an email we sent to that
    /// address.
    ///
    /// What a stolen token gets an attacker: the ability to stop somebody's
    /// reminder emails. Nothing else - it cannot sign in, read coursework,
    /// change an address, or delete anything. That is a deliberately small
    /// blast radius, and it is why the token can safely live in a URL that
    /// sits in an inbox for months.
    /// </summary>
    [ApiController]
    [AllowAnonymous]
    [Route("api/email")]
    public class EmailPreferencesController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly UnsubscribeTokens _tokens;
        private readonly ILogger<EmailPreferencesController> _logger;

        public EmailPreferencesController(
            ApplicationDbContext db,
            UnsubscribeTokens tokens,
            ILogger<EmailPreferencesController> logger)
        {
            _db = db;
            _tokens = tokens;
            _logger = logger;
        }

        /// <summary>
        /// What a mail client calls when somebody presses "unsubscribe".
        ///
        /// POST rather than GET for the real work, because List-Unsubscribe-Post
        /// specifies it and because a GET that changes something gets fired by
        /// every link prefetcher and spam scanner that touches the message -
        /// which would unsubscribe people who never clicked anything.
        /// </summary>
        [HttpPost("unsubscribe")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> Unsubscribe(
            [FromQuery] string? token, CancellationToken ct)
        {
            var userId = _tokens.Validate(token);

            if (userId is null)
            {
                // No detail, on purpose: whether a token is merely malformed or
                // is a valid signature for an unknown account is not something
                // an anonymous caller needs to be able to tell apart.
                return BadRequest(new { message = "That unsubscribe link is not valid." });
            }

            var preference = await _db.NotificationPreferences
                .FirstOrDefaultAsync(p => p.UserId == userId, ct);

            if (preference is null)
            {
                // The signature was ours, so the account existed when the email
                // was sent and has since been deleted. Nothing to switch off,
                // and the honest answer to "stop emailing me" is that it has
                // stopped.
                return Ok(new { message = "You will not receive any more email from PursuitHQ." });
            }

            if (preference.EmailEnabled)
            {
                preference.EmailEnabled = false;
                await _db.SaveChangesAsync(ct);

                _logger.LogInformation("Unsubscribed {UserId} via an email link.", userId);
            }

            return Ok(new { message = "You will not receive any more email from PursuitHQ." });
        }

        /// <summary>
        /// Where the visible link in the footer goes.
        ///
        /// A human clicking a link in an email arrives with a GET, and this
        /// deliberately does not change anything: it hands the token to the
        /// frontend, which shows a page with a button that makes the POST
        /// above. Confirming costs one click and means a prefetched or scanned
        /// link cannot silently turn somebody's reminders off.
        /// </summary>
        [HttpGet("unsubscribe")]
        public IActionResult UnsubscribePage(
            [FromQuery] string? token, [FromServices] IOptions<EmailOptions> options)
        {
            var appUrl = options.Value.AppUrl.TrimEnd('/');

            return Redirect($"{appUrl}/unsubscribe?token={Uri.EscapeDataString(token ?? "")}");
        }
    }
}
