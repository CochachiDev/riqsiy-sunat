using RiqsiySunat.Domain.Common;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Domain.Entities;

public class Empresa : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Ruc { get; set; } = string.Empty;
    public string RazonSocial { get; set; } = string.Empty;
    public string? CorreoNotificacion { get; set; }

    // Campos cifrados con AES-256-GCM en la bóveda (nunca en texto plano)
    public string UsuarioSolEnc { get; set; } = string.Empty;
    public string ClaveSolEnc { get; set; } = string.Empty;
    public string? SireClientIdEnc { get; set; }
    public string? SireClientSecretEnc { get; set; }
    public string? CpeClientIdEnc { get; set; }
    public string? CpeClientSecretEnc { get; set; }

    public TipoUsuarioSol TipoUsuarioSol { get; set; } = TipoUsuarioSol.Desconocido;
    public bool CredencialesValidas { get; set; } = false;
    public bool SireConfigurado { get; set; } = false;
    public bool CpeConfigurado { get; set; } = false;
    public bool Activa { get; set; } = true;
    public bool EsFavorita { get; set; } = false;
    public DateTime? UltimaValidacionUtc { get; set; }

    public Tenant Tenant { get; set; } = null!;
}

public class CreditoMovimiento : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public int Cantidad { get; set; } // Positivo = recarga, Negativo = consumo
    public int SaldoResultante { get; set; }
    public string Modulo { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public Guid? EmpresaId { get; set; }
}

public class AuditLog : BaseEntity
{
    public Guid? TenantId { get; set; }
    public Guid? UsuarioId { get; set; }
    public string Accion { get; set; } = string.Empty;
    public string? Entidad { get; set; }
    public string? Detalle { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public string? TraceId { get; set; }
}
