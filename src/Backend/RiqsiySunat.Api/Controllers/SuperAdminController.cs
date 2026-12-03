using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RiqsiySunat.Api.Security;
using RiqsiySunat.Application.SuperAdmin;
using RiqsiySunat.Contracts.SuperAdmin;
using RiqsiySunat.Domain.Constants;

namespace RiqsiySunat.Api.Controllers;

[ApiController]
[Route("api/v1/superadmin")]
[EnableRateLimiting("general-limit")]
public class SuperAdminController(
    ISuperAdminService superAdminService,
    IValidator<AdjustCreditsRequest> creditsValidator) : ControllerBase
{
    [HttpGet("tenants")]
    [RequirePermission(Permissions.SuperAdmin.GestionarTenants)]
    public async Task<IActionResult> ListTenants(CancellationToken ct)
    {
        var tenants = await superAdminService.ListTenantsAsync(ct);
        return Ok(tenants);
    }

    [HttpPut("tenants/{tenantId:guid}/governance")]
    [RequirePermission(Permissions.SuperAdmin.GestionarTenants)]
    public async Task<IActionResult> UpdateGovernance(Guid tenantId, [FromBody] UpdateTenantGovernanceRequest request, CancellationToken ct)
    {
        var (data, error) = await superAdminService.UpdateTenantGovernanceAsync(tenantId, request, ct);
        return data is null ? BadRequest(new { error }) : Ok(data);
    }

    [HttpPost("tenants/{tenantId:guid}/credits")]
    [RequirePermission(Permissions.SuperAdmin.GestionarCreditos)]
    public async Task<IActionResult> AdjustCredits(Guid tenantId, [FromBody] AdjustCreditsRequest request, CancellationToken ct)
    {
        var validation = await creditsValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(new { error = validation.Errors.First().ErrorMessage });

        var (data, error) = await superAdminService.AdjustCreditsAsync(tenantId, request, ct);
        return data is null ? BadRequest(new { error }) : Ok(data);
    }
}
