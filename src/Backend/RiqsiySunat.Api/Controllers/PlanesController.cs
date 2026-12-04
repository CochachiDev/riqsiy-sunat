using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RiqsiySunat.Application.Planes;

namespace RiqsiySunat.Api.Controllers;

[ApiController]
[Route("api/v1/planes")]
[EnableRateLimiting("general-limit")]
public class PlanesController(IPlanSuscripcionService planService) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> ListPublicos(CancellationToken ct)
    {
        var planes = await planService.GetPlanesAsync(soloPublicos: true, ct);
        var config = await planService.GetPlataformaConfigAsync(ct);
        return Ok(new
        {
            registroPublicoHabilitado = config.RegistroPublicoHabilitado,
            diasTrial = config.DiasTrial,
            planes
        });
    }

    [HttpGet("mi-plan")]
    [Authorize]
    public async Task<IActionResult> GetMiPlan(CancellationToken ct)
    {
        var summary = await planService.GetMiPlanAsync(ct);
        return summary is null ? Unauthorized() : Ok(summary);
    }
}
