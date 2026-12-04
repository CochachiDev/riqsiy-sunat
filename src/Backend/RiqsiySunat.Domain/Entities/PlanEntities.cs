using RiqsiySunat.Domain.Common;

namespace RiqsiySunat.Domain.Entities;

public class PlanSuscripcion : BaseEntity
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public decimal PrecioMensualSoles { get; set; }
    public int DuracionDias { get; set; } = 30;
    public int MaxEmpresas { get; set; } = 3;
    public int MaxUsuarios { get; set; } = 1;
    public int MaxTareasProgramadas { get; set; } = 0;
    public int MaxComprobantesPorLote { get; set; } = 20;
    public int CreditosMensuales { get; set; } = 100;
    public string FeatureFlagsJson { get; set; } = "{\"sire\":true,\"comprobantes\":true,\"buzonSol\":true,\"spot\":true}";
    public bool EsPublico { get; set; } = true;
    public bool Destacado { get; set; }
    public int Orden { get; set; }
    public bool Activo { get; set; } = true;
}

public class SuscripcionPago : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string PlanCodigo { get; set; } = string.Empty;
    public decimal MontoSoles { get; set; }
    public string MetodoPago { get; set; } = "Transferencia";
    public string? ReferenciaOperacion { get; set; }
    public int Meses { get; set; } = 1;
    public int CreditosOtorgados { get; set; }
    public string? Notas { get; set; }
    public Guid? RegistradoPorUsuarioId { get; set; }

    public Tenant Tenant { get; set; } = null!;
}

public class PlataformaConfig : BaseEntity
{
    public bool RegistroPublicoHabilitado { get; set; } = true;
    public int DiasTrial { get; set; } = 15;
    public string WhatsappVentas { get; set; } = string.Empty;
    public string NombreContactoVentas { get; set; } = "Equipo RIQSIY SUNAT";
    public string InstruccionesPago { get; set; } = "Yape, Plin o transferencia bancaria. Envía tu constancia por WhatsApp para activar tu plan al instante.";
}

/// <summary>
/// Registro histórico global de RUCs que ya utilizaron la prueba gratuita (anti-multicuenta en Trial).
/// </summary>
public class TrialRucRegistro : BaseEntity
{
    public string Ruc { get; set; } = string.Empty;
    public Guid TenantId { get; set; }
    public DateTime RegistradoUtc { get; set; } = DateTime.UtcNow;
}
