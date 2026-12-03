using FluentValidation;
using Hangfire;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RiqsiySunat.Api.Security;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Application.Sire;
using RiqsiySunat.Contracts.Sire;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Domain.Constants;

namespace RiqsiySunat.Api.Controllers;

[ApiController]
[Route("api/v1/sire")]
[EnableRateLimiting("general-limit")]
public class SireController(
    ISireService sireService,
    ITenantContext tenantContext,
    IBackgroundJobClient backgroundJobs,
    IValidator<ConsultarSirePropuestaRequest> consultarValidator,
    IValidator<CrearListaComprobantesRequest> crearListaValidator) : ControllerBase
{
    [HttpPost("propuestas/consultar")]
    [RequirePermission(Permissions.Sire.Consultar)]
    public async Task<IActionResult> ConsultarPropuesta([FromBody] ConsultarSirePropuestaRequest request, CancellationToken ct)
    {
        if (!tenantContext.TenantId.HasValue) return Unauthorized();

        var validation = await consultarValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(new { error = validation.Errors.First().ErrorMessage });

        var (propuesta, error) = await sireService.PrepararConsultaPropuestaAsync(request, ct);
        if (propuesta is null)
            return BadRequest(new { error });

        var tenantId = tenantContext.TenantId.Value;
        var correlationId = propuesta.Id.ToString("N")[..12];

        var hangfireId = backgroundJobs.Enqueue<ISireService>("sunat-default", svc =>
            svc.EjecutarConsultaPropuestaAsync(tenantId, propuesta.Id, correlationId, CancellationToken.None));

        return Accepted(new
        {
            job = new SunatJobEnqueuedResponse(hangfireId, propuesta.EmpresaId, "sire_propuesta",
                "Consulta de propuesta SIRE encolada. Recibirás el progreso en vivo."),
            propuesta
        });
    }

    [HttpGet("propuestas")]
    [RequirePermission(Permissions.Sire.Ver)]
    public async Task<IActionResult> ListarPropuestas(
        [FromQuery] Guid? empresaId,
        [FromQuery] string? tipoRegistro,
        [FromQuery] string? periodo,
        CancellationToken ct)
    {
        var items = await sireService.ListarPropuestasAsync(empresaId, tipoRegistro, periodo, ct);
        return Ok(items);
    }

    [HttpGet("propuestas/{id:guid}/comprobantes")]
    [RequirePermission(Permissions.Sire.Ver)]
    public async Task<IActionResult> ObtenerComprobantes(
        Guid id,
        [FromQuery] string? search,
        [FromQuery] string? tipoCpe,
        [FromQuery] string? estadoValidacion,
        [FromQuery] decimal? montoMin,
        [FromQuery] decimal? montoMax,
        [FromQuery] string? fechaDesde,
        [FromQuery] string? fechaHasta,
        CancellationToken ct)
    {
        var page = await sireService.ObtenerComprobantesPropuestaAsync(
            id, search, tipoCpe, estadoValidacion, montoMin, montoMax, fechaDesde, fechaHasta, ct);
        return page is null ? NotFound(new { error = "Propuesta SIRE no encontrada." }) : Ok(page);
    }

    [HttpGet("propuestas/{id:guid}/export-excel")]
    [RequirePermission(Permissions.Sire.Exportar)]
    public async Task<IActionResult> ExportarExcel(Guid id, CancellationToken ct)
    {
        var (bytes, fileName, error) = await sireService.ExportarPropuestaExcelAsync(id, ct);
        if (bytes is null || fileName is null)
            return NotFound(new { error = error ?? "Propuesta no encontrada." });

        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    [HttpPost("listas")]
    [RequirePermission(Permissions.Sire.Ver)]
    public async Task<IActionResult> CrearLista([FromBody] CrearListaComprobantesRequest request, CancellationToken ct)
    {
        var validation = await crearListaValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(new { error = validation.Errors.First().ErrorMessage });

        var (lista, error) = await sireService.CrearListaComprobantesAsync(request, ct);
        if (lista is null)
            return BadRequest(new { error });

        return CreatedAtAction(nameof(ObtenerLista), new { id = lista.Id }, lista);
    }

    [HttpGet("listas")]
    [RequirePermission(Permissions.Sire.Ver)]
    public async Task<IActionResult> ListarListas([FromQuery] Guid? empresaId, CancellationToken ct)
    {
        var items = await sireService.ListarListasAsync(empresaId, ct);
        return Ok(items);
    }

    [HttpGet("listas/{id:guid}")]
    [RequirePermission(Permissions.Sire.Ver)]
    public async Task<IActionResult> ObtenerLista(Guid id, CancellationToken ct)
    {
        var lista = await sireService.ObtenerListaAsync(id, ct);
        return lista is null ? NotFound(new { error = "Lista no encontrada." }) : Ok(lista);
    }

    [HttpDelete("listas/{id:guid}")]
    [RequirePermission(Permissions.Sire.Ver)]
    public async Task<IActionResult> EliminarLista(Guid id, CancellationToken ct)
    {
        var deleted = await sireService.EliminarListaAsync(id, ct);
        return deleted ? NoContent() : NotFound(new { error = "Lista no encontrada." });
    }
}
