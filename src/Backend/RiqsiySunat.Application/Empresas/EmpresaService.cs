using Microsoft.EntityFrameworkCore;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Empresas;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Application.Empresas;

public interface IEmpresaService
{
    Task<IReadOnlyList<EmpresaDto>> GetAllAsync(string? search, CancellationToken ct = default);
    Task<EmpresaDto?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<(EmpresaDto? Data, string? Error)> CreateAsync(CreateEmpresaRequest request, CancellationToken ct = default);
    Task<(EmpresaDto? Data, string? Error)> UpdateAsync(Guid id, UpdateEmpresaRequest request, CancellationToken ct = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);
    Task<DashboardSummaryDto?> GetDashboardSummaryAsync(CancellationToken ct = default);
}

public class EmpresaService : IEmpresaService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly ISecretVault _vault;
    private readonly IAuditService _audit;

    public EmpresaService(IAppDbContext db, ITenantContext tenantContext, ISecretVault vault, IAuditService audit)
    {
        _db = db;
        _tenantContext = tenantContext;
        _vault = vault;
        _audit = audit;
    }

    public async Task<IReadOnlyList<EmpresaDto>> GetAllAsync(string? search, CancellationToken ct = default)
    {
        var query = _db.Empresas.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(e =>
                e.Ruc.Contains(term) ||
                e.RazonSocial.ToLower().Contains(term));
        }

        return await query
            .OrderByDescending(e => e.EsFavorita)
            .ThenBy(e => e.RazonSocial)
            .Select(e => ToDto(e))
            .ToListAsync(ct);
    }

    public async Task<EmpresaDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var empresa = await _db.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        return empresa is null ? null : ToDto(empresa);
    }

    public async Task<(EmpresaDto? Data, string? Error)> CreateAsync(CreateEmpresaRequest request, CancellationToken ct = default)
    {
        if (!_tenantContext.TenantId.HasValue)
            return (null, "Sesión no válida.");

        var ruc = request.Ruc.Trim();
        var tenantId = _tenantContext.TenantId.Value;

        var tenant = await _db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);

        if (tenant is null)
            return (null, "No se encontró tu espacio de trabajo.");

        if (tenant.Estado == TenantStatus.Suspended)
            return (null, "Tu estudio se encuentra suspendido. Contacta a soporte.");

        if (tenant.Estado == TenantStatus.Expired ||
            (tenant.SubscriptionEndsAtUtc.HasValue && tenant.SubscriptionEndsAtUtc.Value <= DateTime.UtcNow))
            return (null, "Tu periodo de prueba o suscripción ha vencido. Activa un plan en Mi Plan para agregar nuevas empresas.");

        var currentCount = await _db.Empresas.CountAsync(ct);
        if (tenant.MaxEmpresas > 0 && currentCount >= tenant.MaxEmpresas)
        {
            return (null, $"Has alcanzado el límite de {tenant.MaxEmpresas} empresa(s) de tu plan {tenant.PlanCodigo}. Mejora tu plan en Mi Plan para registrar más RUCs.");
        }

        var exists = await _db.Empresas.AnyAsync(e => e.Ruc == ruc, ct);
        if (exists)
        {
            return (null, $"Ya tienes registrada una empresa con el RUC {ruc}.");
        }

        // Candado anti-multicuenta en Trial: un mismo RUC solo puede usarse en 1 cuenta gratuita Trial
        if (tenant.Estado == TenantStatus.Trial)
        {
            var usedInOtherTrial = await _db.TrialRucRegistros
                .AsNoTracking()
                .AnyAsync(r => r.Ruc == ruc && r.TenantId != tenantId, ct);

            if (usedInOtherTrial)
            {
                return (null, $"El RUC {ruc} ya utilizó una prueba gratuita anteriormente. Activa un plan en Mi Plan para continuar trabajando con esta empresa.");
            }
        }

        var sireConfigured = !string.IsNullOrWhiteSpace(request.SireClientId) && !string.IsNullOrWhiteSpace(request.SireClientSecret);
        var cpeConfigured = !string.IsNullOrWhiteSpace(request.CpeClientId) && !string.IsNullOrWhiteSpace(request.CpeClientSecret);

        var empresa = new Empresa
        {
            Ruc = ruc,
            RazonSocial = request.RazonSocial.Trim().ToUpperInvariant(),
            CorreoNotificacion = request.CorreoNotificacion?.Trim(),
            UsuarioSolEnc = _vault.Encrypt(request.UsuarioSol.Trim()),
            ClaveSolEnc = _vault.Encrypt(request.ClaveSol.Trim()),
            SireClientIdEnc = sireConfigured ? _vault.Encrypt(request.SireClientId!.Trim()) : null,
            SireClientSecretEnc = sireConfigured ? _vault.Encrypt(request.SireClientSecret!.Trim()) : null,
            CpeClientIdEnc = cpeConfigured ? _vault.Encrypt(request.CpeClientId!.Trim()) : null,
            CpeClientSecretEnc = cpeConfigured ? _vault.Encrypt(request.CpeClientSecret!.Trim()) : null,
            SireConfigurado = sireConfigured,
            CpeConfigurado = cpeConfigured,
            Activa = true
        };

        _db.Empresas.Add(empresa);

        if (tenant.Estado == TenantStatus.Trial)
        {
            var alreadyLogged = await _db.TrialRucRegistros.AsNoTracking().AnyAsync(r => r.Ruc == ruc, ct);
            if (!alreadyLogged)
            {
                _db.TrialRucRegistros.Add(new TrialRucRegistro
                {
                    Ruc = ruc,
                    TenantId = tenantId,
                    RegistradoUtc = DateTime.UtcNow
                });
            }
        }

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("EMPRESA_CREATED", "Empresa", $"RUC {empresa.Ruc} registrado en bóveda cifrada", _tenantContext.TenantId, _tenantContext.UserId, ct);

        return (ToDto(empresa), null);
    }

    public async Task<(EmpresaDto? Data, string? Error)> UpdateAsync(Guid id, UpdateEmpresaRequest request, CancellationToken ct = default)
    {
        var empresa = await _db.Empresas.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (empresa is null) return (null, "Empresa no encontrada.");

        empresa.RazonSocial = request.RazonSocial.Trim().ToUpperInvariant();
        empresa.CorreoNotificacion = request.CorreoNotificacion?.Trim();
        empresa.Activa = request.Activa;
        empresa.EsFavorita = request.EsFavorita;
        empresa.UpdatedAt = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(request.UsuarioSol))
        {
            empresa.UsuarioSolEnc = _vault.Encrypt(request.UsuarioSol.Trim());
            empresa.CredencialesValidas = false;
        }
        if (!string.IsNullOrWhiteSpace(request.ClaveSol))
        {
            empresa.ClaveSolEnc = _vault.Encrypt(request.ClaveSol.Trim());
            empresa.CredencialesValidas = false;
        }
        if (!string.IsNullOrWhiteSpace(request.SireClientId) && !string.IsNullOrWhiteSpace(request.SireClientSecret))
        {
            empresa.SireClientIdEnc = _vault.Encrypt(request.SireClientId.Trim());
            empresa.SireClientSecretEnc = _vault.Encrypt(request.SireClientSecret.Trim());
            empresa.SireConfigurado = true;
        }
        if (!string.IsNullOrWhiteSpace(request.CpeClientId) && !string.IsNullOrWhiteSpace(request.CpeClientSecret))
        {
            empresa.CpeClientIdEnc = _vault.Encrypt(request.CpeClientId.Trim());
            empresa.CpeClientSecretEnc = _vault.Encrypt(request.CpeClientSecret.Trim());
            empresa.CpeConfigurado = true;
        }

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("EMPRESA_UPDATED", "Empresa", $"RUC {empresa.Ruc} actualizado", _tenantContext.TenantId, _tenantContext.UserId, ct);

        return (ToDto(empresa), null);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var empresa = await _db.Empresas.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (empresa is null) return false;

        var ruc = empresa.Ruc;
        _db.Empresas.Remove(empresa);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("EMPRESA_DELETED", "Empresa", $"RUC {ruc} eliminado", _tenantContext.TenantId, _tenantContext.UserId, ct);
        return true;
    }

    public async Task<DashboardSummaryDto?> GetDashboardSummaryAsync(CancellationToken ct = default)
    {
        if (!_tenantContext.TenantId.HasValue) return null;

        var tenant = await _db.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == _tenantContext.TenantId.Value, ct);

        if (tenant is null) return null;

        var empresas = await _db.Empresas.AsNoTracking().ToListAsync(ct);
        var movimientos = await _db.CreditoMovimientos
            .AsNoTracking()
            .OrderByDescending(m => m.CreatedAt)
            .Take(10)
            .Select(m => new CreditoMovimientoDto(m.Id, m.Cantidad, m.SaldoResultante, m.Modulo, m.Descripcion, m.CreatedAt))
            .ToListAsync(ct);

        return new DashboardSummaryDto(
            tenant.Nombre,
            tenant.PlanCodigo,
            tenant.Estado.ToString(),
            tenant.CreditosDisponibles,
            empresas.Count(e => e.Activa),
            empresas.Count,
            empresas.Count(e => e.SireConfigurado),
            empresas.Count(e => e.CpeConfigurado),
            movimientos);
    }

    private static EmpresaDto ToDto(Empresa e) => new(
        e.Id,
        e.Ruc,
        e.RazonSocial,
        e.CorreoNotificacion,
        e.TipoUsuarioSol.ToString(),
        e.CredencialesValidas,
        e.SireConfigurado,
        e.CpeConfigurado,
        e.Activa,
        e.EsFavorita,
        e.UltimaValidacionUtc,
        e.CreatedAt);
}
