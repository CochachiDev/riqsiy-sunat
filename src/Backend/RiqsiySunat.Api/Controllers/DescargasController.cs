using FluentValidation;
using Hangfire;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RiqsiySunat.Api.Security;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Application.Descargas;
using RiqsiySunat.Contracts.Descargas;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Domain.Constants;

namespace RiqsiySunat.Api.Controllers;

[ApiController]
[Route("api/v1/descargas")]
[EnableRateLimiting("general-limit")]
public class DescargasController(
    IDescargaCpeService descargaService,
    ITenantContext tenantContext,
    IBackgroundJobClient backgroundJobs,
    IValidator<SolicitarDescargaMasivaRequest> validator) : ControllerBase
{
    [HttpPost("masiva")]
    [RequirePermission(Permissions.Comprobantes.Descargar)]
    public async Task<IActionResult> SolicitarDescargaMasiva(
        [FromBody] SolicitarDescargaMasivaRequest request,
        CancellationToken ct)
    {
        if (!tenantContext.TenantId.HasValue) return Unauthorized();

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(new { error = validation.Errors.First().ErrorMessage });

        var (job, error) = await descargaService.PrepararDescargaMasivaAsync(request, ct);
        if (job is null)
            return BadRequest(new { error });

        var tenantId = tenantContext.TenantId.Value;
        var correlationId = job.Id.ToString("N")[..12];

        var hangfireId = backgroundJobs.Enqueue<IDescargaCpeService>("sunat-default", svc =>
            svc.EjecutarDescargaMasivaAsync(
                tenantId, job.Id, correlationId,
                request.IncluirXml, request.IncluirCdr, request.IncluirPdf,
                CancellationToken.None));

        return Accepted(new
        {
            enqueued = new SunatJobEnqueuedResponse(hangfireId, job.EmpresaId, "descarga_masiva_cpe",
                "Descarga masiva de comprobantes encolada. Recibirás el progreso en vivo."),
            job
        });
    }

    [HttpGet("jobs")]
    [RequirePermission(Permissions.Comprobantes.Ver)]
    public async Task<IActionResult> ListarJobs([FromQuery] Guid? empresaId, CancellationToken ct)
    {
        var jobs = await descargaService.ListarJobsAsync(empresaId, ct);
        return Ok(jobs);
    }

    [HttpGet("jobs/{id:guid}")]
    [RequirePermission(Permissions.Comprobantes.Ver)]
    public async Task<IActionResult> ObtenerJobDetalle(Guid id, CancellationToken ct)
    {
        var detail = await descargaService.ObtenerJobDetalleAsync(id, ct);
        return detail is null ? NotFound(new { error = "Descarga no encontrada." }) : Ok(detail);
    }

    [HttpGet("jobs/{id:guid}/zip")]
    [RequirePermission(Permissions.Comprobantes.Descargar)]
    public async Task<IActionResult> DescargarZip(Guid id, CancellationToken ct)
    {
        var (bytes, fileName, error) = await descargaService.DescargarJobZipAsync(id, ct);
        if (bytes is null || fileName is null)
            return NotFound(new { error = error ?? "Paquete ZIP no disponible." });

        return File(bytes, "application/zip", fileName);
    }

    [HttpGet("archivos")]
    [RequirePermission(Permissions.Comprobantes.Ver)]
    public async Task<IActionResult> ListarArchivos(
        [FromQuery] Guid? empresaId,
        [FromQuery] string? search,
        CancellationToken ct)
    {
        var archivos = await descargaService.ListarArchivosAsync(empresaId, search, ct);
        return Ok(archivos);
    }

    [HttpGet("archivos/{id:guid}/file")]
    [RequirePermission(Permissions.Comprobantes.Descargar)]
    public async Task<IActionResult> DescargarArchivo(
        Guid id,
        [FromQuery] string tipo = "pdf",
        CancellationToken ct = default)
    {
        var (bytes, contentType, fileName, error) = await descargaService.DescargarArchivoIndividualAsync(id, tipo, ct);
        if (bytes is null || contentType is null || fileName is null)
            return NotFound(new { error = error ?? "Archivo no disponible." });

        return File(bytes, contentType, fileName);
    }

    [HttpGet("archivos/{id:guid}/detalle")]
    [RequirePermission(Permissions.Comprobantes.Ver)]
    public async Task<IActionResult> ObtenerDetalleUbl(Guid id, CancellationToken ct)
    {
        var doc = await descargaService.ObtenerDetalleArchivoAsync(id, ct);
        return doc is null
            ? NotFound(new { error = "No se encontró el XML UBL de este comprobante para leer su detalle de ítems." })
            : Ok(doc);
    }
}
