using FluentValidation;
using Hangfire;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RiqsiySunat.Api.Security;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Application.Comprobantes;
using RiqsiySunat.Contracts.Comprobantes;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Domain.Constants;

namespace RiqsiySunat.Api.Controllers;

[ApiController]
[Route("api/v1/comprobantes")]
[EnableRateLimiting("general-limit")]
public class ComprobantesController(
    IValidacionCpeService validacionService,
    ITenantContext tenantContext,
    IBackgroundJobClient backgroundJobs,
    IValidator<ValidarComprobantesRequest> validarValidator) : ControllerBase
{
    private const long MaxExcelBytes = 5 * 1024 * 1024; // 5 MB

    [HttpPost("validar")]
    [RequirePermission(Permissions.Comprobantes.Validar)]
    public async Task<IActionResult> Validar([FromBody] ValidarComprobantesRequest request, CancellationToken ct)
    {
        if (!tenantContext.TenantId.HasValue) return Unauthorized();

        var validation = await validarValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(new { error = validation.Errors.First().ErrorMessage });

        var (lote, error) = await validacionService.PrepararValidacionAsync(request, ct);
        if (lote is null)
            return BadRequest(new { error });

        var tenantId = tenantContext.TenantId.Value;
        var correlationId = lote.Id.ToString("N")[..12];

        var hangfireId = backgroundJobs.Enqueue<IValidacionCpeService>("sunat-default", svc =>
            svc.EjecutarValidacionLoteAsync(tenantId, lote.Id, correlationId, CancellationToken.None));

        return Accepted(new
        {
            job = new SunatJobEnqueuedResponse(hangfireId, lote.EmpresaId, "validar_cpe",
                "Validación de comprobantes encolada. Recibirás el progreso en vivo."),
            lote
        });
    }

    [HttpPost("validar-excel")]
    [RequirePermission(Permissions.Comprobantes.Validar)]
    [RequestSizeLimit(MaxExcelBytes)]
    public async Task<IActionResult> ValidarDesdeExcel(
        [FromForm] Guid empresaId,
        [FromForm] string? nombreLote,
        IFormFile? archivo,
        CancellationToken ct)
    {
        if (!tenantContext.TenantId.HasValue) return Unauthorized();
        if (archivo is null || archivo.Length == 0)
            return BadRequest(new { error = "Debes adjuntar un archivo Excel (.xlsx)." });
        if (!archivo.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Solo se admiten archivos Excel en formato .xlsx." });

        await using var stream = archivo.OpenReadStream();
        var (lote, error) = await validacionService.PrepararValidacionDesdeExcelAsync(empresaId, nombreLote, stream, ct);
        if (lote is null)
            return BadRequest(new { error });

        var tenantId = tenantContext.TenantId.Value;
        var correlationId = lote.Id.ToString("N")[..12];

        var hangfireId = backgroundJobs.Enqueue<IValidacionCpeService>("sunat-default", svc =>
            svc.EjecutarValidacionLoteAsync(tenantId, lote.Id, correlationId, CancellationToken.None));

        return Accepted(new
        {
            job = new SunatJobEnqueuedResponse(hangfireId, lote.EmpresaId, "validar_cpe",
                "Validación desde Excel encolada. Recibirás el progreso en vivo."),
            lote
        });
    }

    [HttpGet("plantilla-excel")]
    [RequirePermission(Permissions.Comprobantes.Ver)]
    public IActionResult DescargarPlantillaExcel()
    {
        var bytes = validacionService.GenerarPlantillaExcel();
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Plantilla_Validacion_CPE.xlsx");
    }

    [HttpGet("lotes")]
    [RequirePermission(Permissions.Comprobantes.Ver)]
    public async Task<IActionResult> ListarLotes([FromQuery] Guid? empresaId, CancellationToken ct)
    {
        var lotes = await validacionService.ListarLotesAsync(empresaId, ct);
        return Ok(lotes);
    }

    [HttpGet("lotes/{id:guid}")]
    [RequirePermission(Permissions.Comprobantes.Ver)]
    public async Task<IActionResult> ObtenerLote(Guid id, CancellationToken ct)
    {
        var detail = await validacionService.ObtenerLoteDetalleAsync(id, ct);
        return detail is null ? NotFound(new { error = "Lote de validación no encontrado." }) : Ok(detail);
    }

    [HttpGet("lotes/{id:guid}/export-excel")]
    [RequirePermission(Permissions.Comprobantes.Ver)]
    public async Task<IActionResult> ExportarLoteExcel(Guid id, CancellationToken ct)
    {
        var (bytes, fileName, error) = await validacionService.ExportarLoteExcelAsync(id, ct);
        if (bytes is null || fileName is null)
            return NotFound(new { error = error ?? "Lote no encontrado." });

        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }
}
