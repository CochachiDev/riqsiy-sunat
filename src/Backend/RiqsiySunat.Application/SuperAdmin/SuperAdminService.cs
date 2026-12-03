using Microsoft.EntityFrameworkCore;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.SuperAdmin;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Application.SuperAdmin;

public interface ISuperAdminService
{
    Task<IReadOnlyList<TenantAdminDto>> ListTenantsAsync(CancellationToken ct = default);
    Task<(TenantAdminDto? Data, string? Error)> UpdateTenantGovernanceAsync(Guid tenantId, UpdateTenantGovernanceRequest request, CancellationToken ct = default);
    Task<(TenantAdminDto? Data, string? Error)> AdjustCreditsAsync(Guid tenantId, AdjustCreditsRequest request, CancellationToken ct = default);
}

public class SuperAdminService : ISuperAdminService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IAuditService _audit;

    public SuperAdminService(IAppDbContext db, ITenantContext tenantContext, IAuditService audit)
    {
        _db = db;
        _tenantContext = tenantContext;
        _audit = audit;
    }

    public async Task<IReadOnlyList<TenantAdminDto>> ListTenantsAsync(CancellationToken ct = default)
    {
        return await _db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new TenantAdminDto(
                t.Id,
                t.Nombre,
                t.Slug,
                t.PlanCodigo,
                t.Estado.ToString(),
                t.CreditosDisponibles,
                t.FeatureFlagsJson,
                t.Empresas.Count,
                t.Usuarios.Count,
                t.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<(TenantAdminDto? Data, string? Error)> UpdateTenantGovernanceAsync(
        Guid tenantId, UpdateTenantGovernanceRequest request, CancellationToken ct = default)
    {
        var tenant = await _db.Tenants
            .IgnoreQueryFilters()
            .Include(t => t.Empresas)
            .Include(t => t.Usuarios)
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);

        if (tenant is null) return (null, "Estudio no encontrado.");

        if (!Enum.TryParse<TenantStatus>(request.Estado, true, out var status))
            return (null, "Estado de estudio no válido.");

        tenant.PlanCodigo = request.PlanCodigo.Trim().ToUpperInvariant();
        tenant.Estado = status;
        tenant.FeatureFlagsJson = string.IsNullOrWhiteSpace(request.FeatureFlagsJson) ? tenant.FeatureFlagsJson : request.FeatureFlagsJson;
        tenant.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("SUPERADMIN_UPDATE_TENANT", "Tenant", $"Plan={tenant.PlanCodigo}, Estado={tenant.Estado}", tenant.Id, _tenantContext.UserId, ct);

        return (new TenantAdminDto(
            tenant.Id, tenant.Nombre, tenant.Slug, tenant.PlanCodigo, tenant.Estado.ToString(),
            tenant.CreditosDisponibles, tenant.FeatureFlagsJson, tenant.Empresas.Count, tenant.Usuarios.Count, tenant.CreatedAt), null);
    }

    public async Task<(TenantAdminDto? Data, string? Error)> AdjustCreditsAsync(
        Guid tenantId, AdjustCreditsRequest request, CancellationToken ct = default)
    {
        var tenant = await _db.Tenants
            .IgnoreQueryFilters()
            .Include(t => t.Empresas)
            .Include(t => t.Usuarios)
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);

        if (tenant is null) return (null, "Estudio no encontrado.");

        var newBalance = tenant.CreditosDisponibles + request.Cantidad;
        if (newBalance < 0)
            return (null, "El saldo resultante de créditos no puede ser negativo.");

        tenant.CreditosDisponibles = newBalance;
        tenant.UpdatedAt = DateTime.UtcNow;

        _db.CreditoMovimientos.Add(new CreditoMovimiento
        {
            TenantId = tenant.Id,
            Cantidad = request.Cantidad,
            SaldoResultante = newBalance,
            Modulo = "SuperAdmin",
            Descripcion = request.Motivo.Trim()
        });

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("SUPERADMIN_ADJUST_CREDITS", "Tenant", $"Delta={request.Cantidad}, NuevoSaldo={newBalance}", tenant.Id, _tenantContext.UserId, ct);

        return (new TenantAdminDto(
            tenant.Id, tenant.Nombre, tenant.Slug, tenant.PlanCodigo, tenant.Estado.ToString(),
            tenant.CreditosDisponibles, tenant.FeatureFlagsJson, tenant.Empresas.Count, tenant.Usuarios.Count, tenant.CreatedAt), null);
    }
}
