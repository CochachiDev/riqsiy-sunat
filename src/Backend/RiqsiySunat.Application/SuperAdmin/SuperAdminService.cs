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
        var taskCounts = await _db.TareasProgramadas
            .IgnoreQueryFilters()
            .AsNoTracking()
            .GroupBy(t => t.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        var rows = await _db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new
            {
                t.Id,
                t.Nombre,
                t.Slug,
                t.PlanCodigo,
                Estado = t.Estado.ToString(),
                t.CreditosDisponibles,
                t.FeatureFlagsJson,
                TotalEmpresas = t.Empresas.Count,
                TotalUsuarios = t.Usuarios.Count,
                t.CreatedAt,
                t.MaxEmpresas,
                t.MaxUsuarios,
                t.MaxTareasProgramadas,
                t.MaxComprobantesPorLote,
                t.SubscriptionEndsAtUtc,
                Owner = t.Usuarios
                    .OrderBy(u => u.CreatedAt)
                    .Select(u => new { Nombre = u.Nombres + " " + u.Apellidos, u.Email, u.Telefono })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        return rows.Select(t => new TenantAdminDto(
            t.Id, t.Nombre, t.Slug, t.PlanCodigo, t.Estado, t.CreditosDisponibles, t.FeatureFlagsJson,
            t.TotalEmpresas, t.TotalUsuarios, t.CreatedAt,
            t.MaxEmpresas, t.MaxUsuarios, t.MaxTareasProgramadas, t.MaxComprobantesPorLote,
            t.SubscriptionEndsAtUtc, taskCounts.GetValueOrDefault(t.Id, 0),
            t.Owner?.Nombre?.Trim(), t.Owner?.Email, t.Owner?.Telefono)).ToList();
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

        var newPlanCode = request.PlanCodigo.Trim().ToUpperInvariant();
        var planCatalog = await _db.PlanesSuscripcion
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Codigo == newPlanCode, ct);

        var planChanged = !tenant.PlanCodigo.Equals(newPlanCode, StringComparison.OrdinalIgnoreCase);

        tenant.PlanCodigo = newPlanCode;
        tenant.Estado = status;
        tenant.FeatureFlagsJson = string.IsNullOrWhiteSpace(request.FeatureFlagsJson)
            ? (planChanged && planCatalog is not null ? planCatalog.FeatureFlagsJson : tenant.FeatureFlagsJson)
            : request.FeatureFlagsJson;

        tenant.MaxEmpresas = request.MaxEmpresas ?? (planChanged && planCatalog is not null ? planCatalog.MaxEmpresas : tenant.MaxEmpresas);
        tenant.MaxUsuarios = request.MaxUsuarios ?? (planChanged && planCatalog is not null ? planCatalog.MaxUsuarios : tenant.MaxUsuarios);
        tenant.MaxTareasProgramadas = request.MaxTareasProgramadas ?? (planChanged && planCatalog is not null ? planCatalog.MaxTareasProgramadas : tenant.MaxTareasProgramadas);
        tenant.MaxComprobantesPorLote = request.MaxComprobantesPorLote ?? (planChanged && planCatalog is not null ? planCatalog.MaxComprobantesPorLote : tenant.MaxComprobantesPorLote);
        if (request.SubscriptionEndsAtUtc.HasValue)
            tenant.SubscriptionEndsAtUtc = DateTime.SpecifyKind(request.SubscriptionEndsAtUtc.Value, DateTimeKind.Utc);
        tenant.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("SUPERADMIN_UPDATE_TENANT", "Tenant", $"Plan={tenant.PlanCodigo}, Estado={tenant.Estado}, MaxEmp={tenant.MaxEmpresas}", tenant.Id, _tenantContext.UserId, ct);

        var totalTareas = await _db.TareasProgramadas.IgnoreQueryFilters().CountAsync(t => t.TenantId == tenant.Id, ct);
        var owner = tenant.Usuarios.OrderBy(u => u.CreatedAt).FirstOrDefault();

        return (new TenantAdminDto(
            tenant.Id, tenant.Nombre, tenant.Slug, tenant.PlanCodigo, tenant.Estado.ToString(),
            tenant.CreditosDisponibles, tenant.FeatureFlagsJson, tenant.Empresas.Count, tenant.Usuarios.Count, tenant.CreatedAt,
            tenant.MaxEmpresas, tenant.MaxUsuarios, tenant.MaxTareasProgramadas, tenant.MaxComprobantesPorLote,
            tenant.SubscriptionEndsAtUtc, totalTareas,
            owner is null ? null : $"{owner.Nombres} {owner.Apellidos}".Trim(), owner?.Email, owner?.Telefono), null);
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
