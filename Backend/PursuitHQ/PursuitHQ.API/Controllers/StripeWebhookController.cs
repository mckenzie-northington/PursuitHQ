using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PursuitHQ.API.Services;
using Stripe;

namespace PursuitHQ.API.Controllers
{
    /// <summary>
    /// Stripe's webhook. Anonymous - Stripe has no PursuitHQ account - so the
    /// signature is the only authentication, and it is checked before
    /// anything is read.
    ///
    /// Exempt from rate limiting: every Stripe delivery comes from Stripe's
    /// few addresses, and a 429 here is a payment that does not show up.
    ///
    /// The answer is 200 once an event is handled or deliberately ignored, and
    /// 500 only for a failure worth retrying: Stripe retries for three days.
    /// </summary>
    [ApiController]
    [Route("api/stripe/webhook")]
    [AllowAnonymous]
    [DisableRateLimiting]
    public class StripeWebhookController : ControllerBase
    {
        /// <summary>Stripe events are a few KB; anything far bigger is not one.</summary>
        private const int MaxBodyBytes = 512 * 1024;

        private readonly IBillingService _billing;
        private readonly ILogger<StripeWebhookController> _logger;

        public StripeWebhookController(IBillingService billing, ILogger<StripeWebhookController> logger)
        {
            _billing = billing;
            _logger = logger;
        }

        [HttpPost]
        [RequestSizeLimit(MaxBodyBytes)]
        public async Task<IActionResult> Receive(CancellationToken ct)
        {
            var options = _billing.Options;
            if (!options.Enabled) return NotFound();

            string json;
            using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
            {
                json = await reader.ReadToEndAsync(ct);
            }

            Event verified;
            try
            {
                // Not thrown on an API version mismatch: the event body is
                // only read for ids, and the objects are fetched from Stripe
                // with this library's own version.
                verified = EventUtility.ConstructEvent(
                    json,
                    Request.Headers["Stripe-Signature"].ToString(),
                    options.WebhookSecret,
                    throwOnApiVersionMismatch: false);
            }
            catch (StripeException)
            {
                _logger.LogWarning("Rejected a Stripe webhook with a bad signature.");
                return BadRequest();
            }

            // A live event reaching a server that refuses live keys: someone
            // pointed the wrong endpoint here. Accepted so Stripe stops
            // retrying, and not acted on.
            if (verified.Livemode && !options.AllowLiveKeys)
            {
                _logger.LogWarning("Ignored live-mode Stripe event {EventId}.", verified.Id);
                return Ok();
            }

            var stripeEvent = Read(json);
            if (stripeEvent is null) return BadRequest();

            try
            {
                await _billing.HandleEventAsync(stripeEvent, ct);
                return Ok();
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                _logger.LogError(e, "Stripe event {EventId} ({Type}) failed; Stripe will retry.", stripeEvent.Id, stripeEvent.Type);
                return StatusCode(500);
            }
        }

        /// <summary>
        /// The id, type and object ids from a verified event. Read as plain
        /// JSON so a change in an object's shape between API versions cannot
        /// break it. An invoice names its subscription in one of two places,
        /// depending on the API version the event was sent with.
        /// </summary>
        public static StripeWebhookEvent? Read(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                var id = root.GetProperty("id").GetString();
                var type = root.GetProperty("type").GetString();
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(type)) return null;

                string? objectId = null;
                string? subscriptionId = null;

                if (root.TryGetProperty("data", out var data) && data.TryGetProperty("object", out var obj))
                {
                    objectId = Text(obj, "id");
                    subscriptionId = Text(obj, "subscription")
                        ?? (obj.TryGetProperty("parent", out var parent)
                            && parent.ValueKind == JsonValueKind.Object
                            && parent.TryGetProperty("subscription_details", out var details)
                            && details.ValueKind == JsonValueKind.Object
                                ? Text(details, "subscription")
                                : null);
                }

                return new StripeWebhookEvent(id, type, objectId, subscriptionId);
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                return null;
            }
        }

        private static string? Text(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
    }
}
