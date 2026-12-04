using FluentValidation;
using Hangfire;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RiqsiySunat.Api.Security;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Application.Empresas;
using RiqsiySunat.Application.Sunat;
using RiqsiySunat.Contracts.Empresas;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Domain.Constants;

namespace RiqsiySunat.Api.Controllers;

[ApiController]
[Route("api/v1/empresas")]
[EnableRateLimiting("general-limit")]
public class EmpresasController(
    IEmpresaService empresaService,
    ISunatOnboardingService sunatOnboarding,
    IRucLookupClient rucLookupClient,
    ITenantContext tenantContext,
    IBackgroundJobClient backgroundJobs,
    IValidator<CreateEmpresaRequest> createValidator,
    IValidator<UpdateEmpresaRequest> updateValidator) : ControllerBase
{
    [HttpGet("lookup-ruc/{ruc}")]
    [RequirePermission(Permissions.Empresas.Crear)]
    public async Task<IActionResult> LookupRuc(string ruc, CancellationToken ct)
    {
        var (data, error) = await rucLookupClient.LookupAsync(ruc, ct);
        if (data is null)
            return NotFound(new { error = error ?? "No se encontró información para el RUC ingresado." });

        return Ok(data);
    }
    [HttpGet]
    [RequirePermission(Permissions.Empresas.Ver)]
    public async Task<IActionResult> GetAll([FromQuery] string? search, CancellationToken ct)
    {
        var items = await empresaService.GetAllAsync(search, ct);
        return Ok(items);
    }

    [HttpGet("dashboard-summary")]
    [RequirePermission(Permissions.Empresas.Ver)]
    public async Task<IActionResult> GetDashboardSummary(CancellationToken ct)
    {
        var summary = await empresaService.GetDashboardSummaryAsync(ct);
        return summary is null ? NotFound() : Ok(summary);
    }

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.Empresas.Ver)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var item = await empresaService.GetByIdAsync(id, ct);
        return item is null ? NotFound(new { error = "Empresa no encontrada." }) : Ok(item);
    }

    [HttpPost]
    [RequirePermission(Permissions.Empresas.Crear)]
    public async Task<IActionResult> Create([FromBody] CreateEmpresaRequest request, CancellationToken ct)
    {
        var validation = await createValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(new { error = validation.Errors.First().ErrorMessage, errors = validation.Errors.Select(e => e.ErrorMessage) });

        var (data, error) = await empresaService.CreateAsync(request, ct);
        if (data is null)
            return BadRequest(new { error });

        return CreatedAtAction(nameof(GetById), new { id = data.Id }, data);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.Empresas.Editar)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateEmpresaRequest request, CancellationToken ct)
    {
        var validation = await updateValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(new { error = validation.Errors.First().ErrorMessage });

        var (data, error) = await empresaService.UpdateAsync(id, request, ct);
        if (data is null)
            return NotFound(new { error });

        return Ok(data);
    }

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.Empresas.Eliminar)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var deleted = await empresaService.DeleteAsync(id, ct);
        return deleted ? NoContent() : NotFound(new { error = "Empresa no encontrada." });
    }

    [HttpGet("{id:guid}/sesion-estado")]
    [RequirePermission(Permissions.Empresas.Ver)]
    public async Task<IActionResult> GetSessionStatus(Guid id, CancellationToken ct)
    {
        var status = await sunatOnboarding.GetSessionStatusAsync(id, ct);
        return status is null ? NotFound(new { error = "Empresa no encontrada." }) : Ok(status);
    }

    [HttpPost("{id:guid}/validar-sol")]
    [RequirePermission(Permissions.Empresas.ValidarCredenciales)]
    public async Task<IActionResult> ValidarClaveSol(Guid id, CancellationToken ct)
    {
        if (!tenantContext.TenantId.HasValue) return Unauthorized();

        var empresa = await empresaService.GetByIdAsync(id, ct);
        if (empresa is null) return NotFound(new { error = "Empresa no encontrada." });

        var tenantId = tenantContext.TenantId.Value;
        var correlationId = Guid.NewGuid().ToString("N")[..12];

        var hangfireId = backgroundJobs.Enqueue<ISunatOnboardingService>(svc =>
            svc.EjecutarValidacionSolAsync(tenantId, id, correlationId, CancellationToken.None));

        return Accepted(new SunatJobEnqueuedResponse(
            hangfireId, id, "validar_sol", "Validación SOL encolada. Recibirás el progreso en vivo."));
    }

    [HttpPost("{id:guid}/obtener-credenciales-api")]
    [RequirePermission(Permissions.Empresas.ValidarCredenciales)]
    public async Task<IActionResult> ObtenerCredencialesApi(
        Guid id,
        [FromBody] ObtenerCredencialesApiRequest? request,
        CancellationToken ct)
    {
        if (!tenantContext.TenantId.HasValue) return Unauthorized();

        var empresa = await empresaService.GetByIdAsync(id, ct);
        if (empresa is null) return NotFound(new { error = "Empresa no encontrada." });

        var tenantId = tenantContext.TenantId.Value;
        var correlationId = Guid.NewGuid().ToString("N")[..12];
        var req = request ?? new ObtenerCredencialesApiRequest();

        var hangfireId = backgroundJobs.Enqueue<ISunatOnboardingService>(svc =>
            svc.EjecutarAutoCredencialesApiAsync(tenantId, id, correlationId, req.ObtenerSire, req.ObtenerValidacionCpe, CancellationToken.None));

        return Accepted(new SunatJobEnqueuedResponse(
            hangfireId, id, "obtener_credenciales_api", "Obtención automática de credenciales API encolada."));
    }
}
