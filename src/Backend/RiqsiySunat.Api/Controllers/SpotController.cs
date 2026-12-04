using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RiqsiySunat.Api.Security;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Application.Spot;
using RiqsiySunat.Contracts.Spot;
using RiqsiySunat.Domain.Constants;

namespace RiqsiySunat.Api.Controllers;

[ApiController]
[Route("api/v1/spot")]
[Authorize]
public class SpotController : ControllerBase
{
    private readonly ISpotService _spotService;
    private readonly ITenantContext _tenantContext;
    private readonly IBackgroundJobClient _backgroundJobs;

    public SpotController(
        ISpotService spotService,
        ITenantContext tenantContext,
        IBackgroundJobClient backgroundJobs)
    {
        _spotService = spotService;
        _tenantContext = tenantContext;
        _backgroundJobs = backgroundJobs;
    }

    [HttpGet("consultas")]
    [RequirePermission(Permissions.Spot.Ver)]
    public async Task<IActionResult> ListarConsultas(
        [FromQuery] Guid? empresaId,
        [FromQuery] string? tipoSpot,
        CancellationToken ct)
    {
        var list = await _spotService.ListarConsultasAsync(empresaId, tipoSpot, ct);
        return Ok(list);
    }

    [HttpGet("consultas/{id:guid}")]
    [RequirePermission(Permissions.Spot.Ver)]
    public async Task<IActionResult> ObtenerDetalle(
        Guid id,
        [FromQuery] string? search,
        CancellationToken ct)
    {
        var detail = await _spotService.ObtenerDetalleAsync(id, search, ct);
        if (detail is null) return NotFound(new { message = "Consulta SPOT no encontrada." });
        return Ok(detail);
    }

    [HttpPost("consultas")]
    [RequirePermission(Permissions.Spot.Consultar)]
    public async Task<IActionResult> Consultar([FromBody] ConsultarSpotRequest request, CancellationToken ct)
    {
        if (!_tenantContext.TenantId.HasValue)
            return Unauthorized(new { message = "Sesión no válida." });

        var (consulta, error) = await _spotService.PrepararConsultaAsync(request, ct);
        if (consulta is null)
            return BadRequest(new { message = error ?? "No se pudo iniciar la consulta SPOT." });

        var tenantId = _tenantContext.TenantId.Value;
        var correlationId = $"spot-{consulta.Id:N}"[..24];
        var jobId = _backgroundJobs.Enqueue<ISpotService>(
            svc => svc.EjecutarConsultaAsync(tenantId, consulta.Id, correlationId, CancellationToken.None));

        return Accepted(new ConsultarSpotResponse(
            jobId,
            consulta,
            $"Consulta de {consulta.TipoSpot} encolada ({consulta.TotalVentanas} ventana{(consulta.TotalVentanas == 1 ? "" : "s")} mensual{(consulta.TotalVentanas == 1 ? "" : "es")})."));
    }

    [HttpGet("consultas/{id:guid}/export-excel")]
    [RequirePermission(Permissions.Spot.Ver)]
    public async Task<IActionResult> ExportarExcel(Guid id, CancellationToken ct)
    {
        var (bytes, fileName, error) = await _spotService.ExportarExcelAsync(id, ct);
        if (bytes is null || bytes.Length == 0)
            return NotFound(new { message = error ?? "No se pudo exportar la consulta SPOT." });

        return File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName ?? "spot_sunat.xlsx");
    }
}
