using RiqsiySunat.Domain.Common;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Domain.Entities;

public class BuzonMensaje : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid EmpresaId { get; set; }
    public string SunatMsgId { get; set; } = string.Empty;
    public string? CodigoDocumento { get; set; }
    public string Asunto { get; set; } = string.Empty;
    public string Remitente { get; set; } = "SUNAT";
    public string Categoria { get; set; } = "Notificaciones";
    public bool Urgente { get; set; }
    public bool Leido { get; set; }
    public bool TieneAdjuntos { get; set; }
    public DateTime FechaNotificacionUtc { get; set; } = DateTime.UtcNow;
    public string? ResumenContenido { get; set; }
    public string AdjuntosJson { get; set; } = "[]";
    public string RawMetadataJson { get; set; } = "{}";
    public DateTime SincronizadoUtc { get; set; } = DateTime.UtcNow;

    public Empresa Empresa { get; set; } = null!;
}

public class TareaProgramada : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid EmpresaId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public TipoTareaProgramada TipoTarea { get; set; } = TipoTareaProgramada.BuzonSol;
    public string CronExpression { get; set; } = "0 8 * * 1-5";
    public string ZonaHoraria { get; set; } = "America/Lima";
    public string ParametrosJson { get; set; } = "{}";
    public CanalNotificacion CanalNotificacion { get; set; } = CanalNotificacion.Ninguno;
    public string? DestinoNotificacion { get; set; }
    public bool Activa { get; set; } = true;
    public string HangfireJobId { get; set; } = string.Empty;
    public DateTime? UltimaEjecucionUtc { get; set; }
    public string? UltimoEstado { get; set; }
    public string? UltimoResumen { get; set; }
    public int TotalEjecuciones { get; set; }

    public Empresa Empresa { get; set; } = null!;
}
