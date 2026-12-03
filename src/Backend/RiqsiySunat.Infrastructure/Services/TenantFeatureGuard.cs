using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Infrastructure.Services;

public class TenantFeatureGuard : ITenantFeatureGuard
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public TenantFeatureGuard(IAppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    public async Task<(bool Allowed, string? Error)> EnsureModuleEnabledAsync(string moduleKey, CancellationToken ct = default)
    {
        if (!_tenantContext.TenantId.HasValue)
            return (false, "Sesión no válida.");

        var tenant = await _db.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == _tenantContext.TenantId.Value, ct);

        if (tenant is null)
            return (false, "No se encontró el espacio de trabajo.");

        if (tenant.Estado == TenantStatus.Suspended)
            return (false, "Tu estudio se encuentra suspendido. Contacta a soporte.");

        if (string.IsNullOrWhiteSpace(tenant.FeatureFlagsJson))
            return (true, null);

        try
        {
            using var doc = JsonDocument.Parse(tenant.FeatureFlagsJson);
            if (doc.RootElement.TryGetProperty(moduleKey, out var prop) && prop.ValueKind == JsonValueKind.False)
            {
                return (false, "Este módulo no está habilitado en tu plan actual.");
            }
        }
        catch
        {
            // Si el JSON no es legible, no bloquear por defecto
        }

        return (true, null);
    }
}
