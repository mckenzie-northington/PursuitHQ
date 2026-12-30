using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using PursuitHQ.API.Services;

namespace PursuitHQ.API.Controllers
{
    /// <summary>
    /// What is switched on right now. Anonymous, because the landing and
    /// pricing pages need it before anybody signs in.
    /// </summary>
    [ApiController]
    [AllowAnonymous]
    [Route("api/app-status")]
    public class AppStatusController : ControllerBase
    {
        [HttpGet]
        public ActionResult<AppStatusDto> Get(
            [FromServices] BillingOptions billing, [FromServices] IOptions<PlanOptions> plans) =>
            Ok(new AppStatusDto(billing.Enabled, plans.Value.AiPaused));
    }

    public record AppStatusDto(bool BillingEnabled, bool AiPaused);
}
