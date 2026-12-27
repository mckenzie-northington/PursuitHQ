using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;

namespace PursuitHQ.API.Controllers
{
    /// <summary>
    /// Upgrading, managing billing, and the billing side of the plan.
    ///
    /// Nothing here changes a plan on the client's word. Checkout and the
    /// portal hand the student to Stripe; the plan changes only when Stripe
    /// says a payment happened (the webhook, or the success page asking Stripe
    /// directly about the student's own session).
    /// </summary>
    [Route("api/billing")]
    [EnableRateLimiting("billing")]
    public class BillingController : ApiControllerBase
    {
        private readonly IBillingService _billing;
        private readonly ApplicationDbContext _db;

        public BillingController(IBillingService billing, ApplicationDbContext db)
        {
            _billing = billing;
            _db = db;
        }

        [HttpGet]
        public async Task<ActionResult<BillingStatusDto>> Status(CancellationToken ct)
        {
            var user = await _db.Users
                .Where(u => u.Id == CurrentUserId)
                .Select(u => new
                {
                    u.PlanTier,
                    u.SubscriptionStatus,
                    u.PlanExpiresAtUtc,
                    u.PlanCancelAtPeriodEnd,
                    u.StripeCustomerId,
                    u.DateOfBirth
                })
                .FirstOrDefaultAsync(ct);

            if (user is null) return Unauthorized();

            var now = DateTime.UtcNow;
            var isPro = EntitlementService.IsPro(user.PlanTier, user.SubscriptionStatus, user.PlanExpiresAtUtc, now);

            return Ok(new BillingStatusDto
            {
                Enabled = _billing.Options.Enabled,
                Plan = !isPro ? "free" : user.PlanTier == PlanTier.SemesterPass ? "semester_pass" : "pro_monthly",
                IsPro = isPro,
                PastDue = isPro && user.SubscriptionStatus == SubscriptionStatus.PastDue,
                CancelAtPeriodEnd = isPro && user.PlanCancelAtPeriodEnd,
                PlanExpiresAtUtc = user.PlanExpiresAtUtc is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc) : null,
                CanManage = _billing.Options.Enabled && !string.IsNullOrEmpty(user.StripeCustomerId),
                NeedsGuardianPermission = AgePolicy.NeedsGuardianPermission(user.DateOfBirth, AgePolicy.Today)
            });
        }

        [HttpPost("checkout")]
        public async Task<ActionResult<BillingRedirectDto>> Checkout(StartCheckoutDto dto, CancellationToken ct)
        {
            var plan = dto.Plan switch
            {
                "monthly" => CheckoutPlan.Monthly,
                "semester" => CheckoutPlan.Semester,
                _ => (CheckoutPlan?)null
            };

            if (plan is null)
            {
                return BadRequest(new DTOs.ApiErrorDto("UnknownPlan", "Choose monthly or semester."));
            }

            // California's automatic renewal law (Bus. & Prof. Code 17602)
            // wants consent to the renewal terms themselves, not just to the
            // terms of service, so the pricing page asks for it with its own
            // checkbox. Refused here too, so no other client can skip it.
            if (plan == CheckoutPlan.Monthly && !dto.AgreedToAutoRenewal)
            {
                return BadRequest(new DTOs.ApiErrorDto("AutoRenewalConsentRequired",
                    "Tick the box to agree that the monthly plan renews automatically until you cancel."));
            }

            // Under 18, or a date of birth not given yet: the pricing page asks
            // for a parent or guardian's permission. Decided from the account,
            // not from what the page sent.
            var birthday = await _db.Users
                .Where(u => u.Id == CurrentUserId)
                .Select(u => u.DateOfBirth)
                .FirstOrDefaultAsync(ct);
            var needsGuardian = AgePolicy.NeedsGuardianPermission(birthday, AgePolicy.Today);

            if (needsGuardian && !dto.HasGuardianPermission)
            {
                return BadRequest(new DTOs.ApiErrorDto("GuardianPermissionRequired",
                    "Tick the box to confirm that a parent or guardian has given you permission to buy this."));
            }

            // UTC like every billing timestamp: these are moments of consent,
            // agreed with Stripe, not wall-clock times.
            var now = DateTime.UtcNow;

            return Respond(await _billing.StartCheckoutAsync(CurrentUserId, plan.Value, ct,
                autoRenewConsentUtc: plan == CheckoutPlan.Monthly ? now : null,
                guardianPermissionUtc: needsGuardian ? now : null));
        }

        [HttpPost("portal")]
        public async Task<ActionResult<BillingRedirectDto>> Portal(CancellationToken ct) =>
            Respond(await _billing.OpenPortalAsync(CurrentUserId, ct));

        /// <summary>
        /// Called by the success page with the session id Stripe put in its
        /// address. Asks Stripe about it directly, so the upgrade shows at once
        /// even if the webhook is slow. Another user's session id does nothing.
        /// </summary>
        [HttpPost("sync")]
        public async Task<ActionResult<BillingStatusDto>> Sync(SyncCheckoutDto dto, CancellationToken ct)
        {
            await _billing.SyncCheckoutAsync(CurrentUserId, dto.SessionId, ct);
            return await Status(ct);
        }

        private ActionResult<BillingRedirectDto> Respond(BillingRedirect result) =>
            result.Url is not null
                ? Ok(new BillingRedirectDto { Url = result.Url })
                : StatusCode(result.StatusCode, result.Error);
    }

    public class StartCheckoutDto
    {
        /// <summary>"monthly" or "semester".</summary>
        [Required]
        public string Plan { get; set; } = string.Empty;

        /// <summary>
        /// The pricing page's "renews automatically until I cancel" checkbox.
        /// Required for the monthly plan; a Semester Pass does not renew.
        /// </summary>
        public bool AgreedToAutoRenewal { get; set; }

        /// <summary>
        /// The pricing page's "a parent or guardian has given me permission"
        /// checkbox. Required when the account is under 18; ignored otherwise.
        /// </summary>
        public bool HasGuardianPermission { get; set; }
    }

    public class SyncCheckoutDto
    {
        [Required]
        [MaxLength(255)]
        [RegularExpression("^cs_[A-Za-z0-9_]+$", ErrorMessage = "That isn't a checkout session id.")]
        public string SessionId { get; set; } = string.Empty;
    }

    public class BillingRedirectDto
    {
        public string Url { get; set; } = string.Empty;
    }

    public class BillingStatusDto
    {
        /// <summary>False until Stripe is set up on this server; the pricing page says "coming soon".</summary>
        public bool Enabled { get; set; }

        /// <summary>free, pro_monthly or semester_pass. A lapsed plan is "free".</summary>
        public string Plan { get; set; } = "free";

        public bool IsPro { get; set; }

        /// <summary>The last renewal failed. Still Pro while Stripe retries the card.</summary>
        public bool PastDue { get; set; }

        /// <summary>Cancelled, running to PlanExpiresAtUtc.</summary>
        public bool CancelAtPeriodEnd { get; set; }

        /// <summary>UTC with a "Z".</summary>
        public DateTime? PlanExpiresAtUtc { get; set; }

        /// <summary>Has a Stripe customer, so the portal has something to show.</summary>
        public bool CanManage { get; set; }

        /// <summary>Under 18 or unknown: the pricing page asks for a parent or guardian's permission.</summary>
        public bool NeedsGuardianPermission { get; set; }
    }
}
