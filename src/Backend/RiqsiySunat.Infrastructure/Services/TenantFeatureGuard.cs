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

        if (tenant.Estado == TenantStatus.Expired ||
            (tenant.SubscriptionEndsAtUtc.HasValue && tenant.SubscriptionEndsAtUtc.Value <= DateTime.UtcNow))
            return (false, "Tu periodo de prueba o suscripción ha vencido. Activa un plan en la sección Mi Plan para seguir operando con SUNAT.");

        if (string.IsNullOrWhiteSpace(tenant.FeatureFlagsJson))
            return (true, null);

        try
        {
            using var doc = JsonDocument.Parse(tenant.FeatureFlagsJson);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Name.Equals(moduleKey, StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.False)
                {
                    return (false, "Este módulo no está incluido en tu plan actual. Puedes mejorarlo desde Mi Plan.");
                }
            }
        }
        catch
        {
            // Si el JSON no es legible, no bloquear por defecto
        }

        return (true, null);
    }
}
