using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RiqsiySunat.Api.Security;
using RiqsiySunat.Application.Buzon;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Buzon;
using RiqsiySunat.Domain.Constants;

namespace RiqsiySunat.Api.Controllers;

[ApiController]
[Route("api/v1/buzon")]
[Authorize]
public class BuzonController : ControllerBase
{
    private readonly IBuzonService _buzonService;
    private readonly ITenantContext _tenantContext;
    private readonly IBackgroundJobClient _backgroundJobs;

    public BuzonController(
        IBuzonService buzonService,
        ITenantContext tenantContext,
        IBackgroundJobClient backgroundJobs)
    {
        _buzonService = buzonService;
        _tenantContext = tenantContext;
        _backgroundJobs = backgroundJobs;
    }

    [HttpGet("resumen")]
    [RequirePermission(Permissions.Buzon.Ver)]
    public async Task<IActionResult> ObtenerResumen([FromQuery] Guid? empresaId, CancellationToken ct)
    {
        var resumen = await _buzonService.ObtenerResumenAsync(empresaId, ct);
        return Ok(resumen);
    }

    [HttpGet("mensajes")]
    [RequirePermission(Permissions.Buzon.Ver)]
    public async Task<IActionResult> ListarMensajes(
        [FromQuery] Guid? empresaId,
        [FromQuery] string? categoria,
        [FromQuery] bool soloNoLeidos = false,
        [FromQuery] bool soloUrgentes = false,
        [FromQuery] bool soloConAdjuntos = false,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var list = await _buzonService.ListarMensajesAsync(
            empresaId, categoria, soloNoLeidos, soloUrgentes, soloConAdjuntos, search, ct);
        return Ok(list);
    }

    [HttpPost("sincronizar")]
    [RequirePermission(Permissions.Buzon.Sincronizar)]
    public async Task<IActionResult> Sincronizar([FromBody] SincronizarBuzonRequest request, CancellationToken ct)
    {
        if (!_tenantContext.TenantId.HasValue)
            return Unauthorized(new { message = "Sesión no válida." });

        var (empresaIds, error) = await _buzonService.PrepararSincronizacionAsync(request, ct);
        if (empresaIds is null || empresaIds.Count == 0)
            return BadRequest(new { message = error ?? "No se pudo iniciar la sincronización." });

        var tenantId = _tenantContext.TenantId.Value;
        var correlationId = $"buzon-sync-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}-{Guid.NewGuid():N}"[..36];
        var idsArray = empresaIds.ToArray();
        var maxMensajes = Math.Clamp(request.MaxMensajes, 5, 100);

        var jobId = _backgroundJobs.Enqueue<IBuzonService>(
            svc => svc.EjecutarSincronizacionAsync(tenantId, idsArray, correlationId, maxMensajes, CancellationToken.None));

        return Accepted(new SincronizarBuzonResponse(
            jobId,
            idsArray.Length,
            $"Sincronización de Buzón SOL iniciada para {idsArray.Length} empresa{(idsArray.Length == 1 ? "" : "s")}."));
    }

    [HttpPatch("mensajes/{id:guid}/leido")]
    [RequirePermission(Permissions.Buzon.Ver)]
    public async Task<IActionResult> MarcarLeido(Guid id, [FromBody] MarcarLeidoRequest request, CancellationToken ct)
    {
        var (ok, error) = await _buzonService.MarcarLeidoAsync(id, request.Leido, ct);
        if (!ok) return NotFound(new { message = error ?? "Mensaje no encontrado." });
        return Ok(new { ok = true, leido = request.Leido });
    }

    [HttpGet("mensajes/{id:guid}/adjuntos/{index:int}")]
    [RequirePermission(Permissions.Buzon.Ver)]
    public async Task<IActionResult> DescargarAdjunto(Guid id, int index, CancellationToken ct)
    {
        var (bytes, fileName, error) = await _buzonService.DescargarAdjuntoAsync(id, index, ct);
        if (bytes is null || bytes.Length == 0)
            return BadRequest(new { message = error ?? "No fue posible descargar el adjunto." });

        return File(bytes, "application/pdf", fileName ?? $"notificacion-{index + 1}.pdf");
    }
}
