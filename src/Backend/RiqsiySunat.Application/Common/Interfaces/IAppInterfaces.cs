using Microsoft.EntityFrameworkCore;
using RiqsiySunat.Domain.Entities;

namespace RiqsiySunat.Application.Common.Interfaces;

public interface IAppDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<Usuario> Usuarios { get; }
    DbSet<Rol> Roles { get; }
    DbSet<Permiso> Permisos { get; }
    DbSet<UsuarioRol> UsuarioRoles { get; }
    DbSet<RolPermiso> RolPermisos { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<Empresa> Empresas { get; }
    DbSet<CreditoMovimiento> CreditoMovimientos { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<SirePropuesta> SirePropuestas { get; }
    DbSet<SireComprobante> SireComprobantes { get; }
    DbSet<ListaComprobantes> ListasComprobantes { get; }
    DbSet<ValidacionLote> ValidacionLotes { get; }
    DbSet<ProcesoJob> ProcesoJobs { get; }
    DbSet<CpeArchivo> CpeArchivos { get; }
    DbSet<BuzonMensaje> BuzonMensajes { get; }
    DbSet<TareaProgramada> TareasProgramadas { get; }
    DbSet<SpotConsulta> SpotConsultas { get; }
    DbSet<PlanSuscripcion> PlanesSuscripcion { get; }
    DbSet<SuscripcionPago> SuscripcionPagos { get; }
    DbSet<PlataformaConfig> PlataformaConfigs { get; }
    DbSet<TrialRucRegistro> TrialRucRegistros { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface ITenantFeatureGuard
{
    Task<(bool Allowed, string? Error)> EnsureModuleEnabledAsync(string moduleKey, CancellationToken ct = default);
}

public interface ITenantContext
{
    Guid? TenantId { get; }
    Guid? UserId { get; }
    bool IsPlatformAdmin { get; }
    void SetContext(Guid tenantId, Guid? userId = null, bool isPlatformAdmin = false);
}

public interface IPasswordHasher
{
    string HashPassword(string password);
    bool VerifyPassword(string password, string hash);
}

public interface IJwtTokenGenerator
{
    (string Token, DateTime ExpiresAtUtc) GenerateAccessToken(
        Usuario usuario,
        IEnumerable<string> roles,
        IEnumerable<string> permisos);

    string GenerateSecureRefreshToken();
    string ComputeTokenHash(string rawToken);
}

public interface ISecretVault
{
    string Encrypt(string plainText);
    string Decrypt(string cipherText);
}

public interface IAuditService
{
    Task LogAsync(string accion, string? entidad = null, string? detalle = null, Guid? tenantId = null, Guid? usuarioId = null, CancellationToken ct = default);
}
