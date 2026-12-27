using Microsoft.AspNetCore.Mvc;
using PursuitHQ.API.DTOs;
using PursuitHQ.API.Models;
using PursuitHQ.API.Services;

namespace PursuitHQ.API.Controllers
{
    /// <summary>
    /// The signed-in student's plan and AI credits. Read-only: credits only
    /// ever change inside the AI endpoints that spend them.
    /// </summary>
    [Route("api/usage")]
    public class UsageController : ApiControllerBase
    {
        private readonly IEntitlementService _entitlements;

        public UsageController(IEntitlementService entitlements)
        {
            _entitlements = entitlements;
        }

        [HttpGet]
        public async Task<ActionResult<UsageDto>> Get(CancellationToken ct)
        {
            var summary = await _entitlements.GetUsageAsync(CurrentUserId, ct);

            return Ok(new UsageDto
            {
                Plan = summary.Plan.Tier switch
                {
                    PlanTier.ProMonthly => "pro_monthly",
                    PlanTier.SemesterPass => "semester_pass",
                    _ => "free"
                },
                IsPro = summary.Plan.IsPro,
                PlanExpiresAtUtc = summary.Plan.PlanExpiresAtUtc is { } at
                    ? DateTime.SpecifyKind(at, DateTimeKind.Utc)
                    : null,
                EmailVerified = summary.Plan.EmailVerified,
                FreeTierPaused = summary.FreeTierPaused,
                Features = summary.Features.Select(f => new FeatureUsageDto
                {
                    Feature = f.Feature.ToString(),
                    Label = AiLimitErrorDto.Label(f.Feature),
                    Limit = f.Limit,
                    Used = f.Used,
                    Remaining = f.Remaining,
                    Period = f.Period.ToString(),
                    ResetsAtUtc = f.ResetsAtUtc
                }).ToList()
            });
        }
    }

    public class UsageDto
    {
        /// <summary>free, pro_monthly or semester_pass. An expired pass is "free".</summary>
        public string Plan { get; set; } = "free";

        public bool IsPro { get; set; }

        /// <summary>UTC with a "Z": an instant, unlike the app's wall-clock times.</summary>
        public DateTime? PlanExpiresAtUtc { get; set; }

        public bool EmailVerified { get; set; }

        /// <summary>Free AI is paused for the rest of the month (budget cap).</summary>
        public bool FreeTierPaused { get; set; }

        public List<FeatureUsageDto> Features { get; set; } = new();
    }

    public class FeatureUsageDto
    {
        public string Feature { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public int Limit { get; set; }
        public int Used { get; set; }
        public int Remaining { get; set; }

        /// <summary>"Monthly" or "Lifetime".</summary>
        public string Period { get; set; } = string.Empty;

        /// <summary>UTC with a "Z". Null for one-time credits, or when Pro ends first.</summary>
        public DateTime? ResetsAtUtc { get; set; }
    }
}
