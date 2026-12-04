using RiqsiySunat.Domain.Common;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Domain.Entities;

public class Tenant : BaseEntity
{
    public string Nombre { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string PlanCodigo { get; set; } = "TRIAL";
    public TenantStatus Estado { get; set; } = TenantStatus.Trial;
    public int CreditosDisponibles { get; set; } = 100;
    public int MaxEmpresas { get; set; } = 3;
    public int MaxUsuarios { get; set; } = 1;
    public int MaxTareasProgramadas { get; set; } = 0;
    public int MaxComprobantesPorLote { get; set; } = 20;
    public DateTime? SubscriptionEndsAtUtc { get; set; }
    public string FeatureFlagsJson { get; set; } = "{\"sire\":true,\"comprobantes\":true,\"buzonSol\":true,\"spot\":true}";

    public ICollection<Usuario> Usuarios { get; set; } = new List<Usuario>();
    public ICollection<Empresa> Empresas { get; set; } = new List<Empresa>();
}

public class Usuario : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Nombres { get; set; } = string.Empty;
    public string Apellidos { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Telefono { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public bool IsPlatformAdmin { get; set; } = false;
    public int FailedLoginAttempts { get; set; } = 0;
    public DateTime? LockoutEndUtc { get; set; }

    public Tenant Tenant { get; set; } = null!;
    public ICollection<UsuarioRol> UsuarioRoles { get; set; } = new List<UsuarioRol>();
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
}

public class Rol : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;

    public ICollection<UsuarioRol> UsuarioRoles { get; set; } = new List<UsuarioRol>();
    public ICollection<RolPermiso> RolPermisos { get; set; } = new List<RolPermiso>();
}

public class Permiso : BaseEntity
{
    public string Codigo { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;

    public ICollection<RolPermiso> RolPermisos { get; set; } = new List<RolPermiso>();
}

public class UsuarioRol
{
    public Guid UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public Guid RolId { get; set; }
    public Rol Rol { get; set; } = null!;
}

public class RolPermiso
{
    public Guid RolId { get; set; }
    public Rol Rol { get; set; } = null!;
    public Guid PermisoId { get; set; }
    public Permiso Permiso { get; set; } = null!;
}

public class RefreshToken : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid UsuarioId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public bool IsRevoked { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedByTokenHash { get; set; }
    public string? CreatedByIp { get; set; }
    public string? RevokedByIp { get; set; }

    public Usuario Usuario { get; set; } = null!;
}
