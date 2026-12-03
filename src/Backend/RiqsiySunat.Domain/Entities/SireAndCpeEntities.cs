using RiqsiySunat.Domain.Common;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Domain.Entities;

public class SirePropuesta : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid EmpresaId { get; set; }
    public TipoRegistroSire TipoRegistro { get; set; }
    public string Periodo { get; set; } = string.Empty; // YYYYMM
    public string? NumTicketSunat { get; set; }
    public string? NombreArchivoSunat { get; set; }
    public int TotalRegistros { get; set; }
    public decimal TotalBaseImponible { get; set; }
    public decimal TotalIgv { get; set; }
    public decimal MontoTotal { get; set; }
    public EstadoJob Estado { get; set; } = EstadoJob.Pendiente;
    public string? MensajeError { get; set; }
    public DateTime? ConsultadoUtc { get; set; }

    public Empresa Empresa { get; set; } = null!;
    public ICollection<SireComprobante> Comprobantes { get; set; } = new List<SireComprobante>();
}

public class SireComprobante : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid PropuestaId { get; set; }
    public Guid EmpresaId { get; set; }
    public string? CarSunat { get; set; }
    public string RucEmisor { get; set; } = string.Empty;
    public string RazonSocialEmisor { get; set; } = string.Empty;
    public string TipoCpe { get; set; } = string.Empty; // 01, 03, 07, 08...
    public string Serie { get; set; } = string.Empty;
    public string Numero { get; set; } = string.Empty;
    public DateOnly? FechaEmision { get; set; }
    public DateOnly? FechaVencimiento { get; set; }
    public string Moneda { get; set; } = "PEN";
    public decimal? TipoCambio { get; set; }
    public decimal BaseImponible { get; set; }
    public decimal Igv { get; set; }
    public decimal ImporteTotal { get; set; }

    // Resultado de Validación CPE (API Oficial)
    public string? EstadoValidacionSunat { get; set; }
    public string? EstadoContribuyente { get; set; }
    public string? CondicionDomicilio { get; set; }
    public DateTime? ValidadoUtc { get; set; }

    public string MetadataJson { get; set; } = "{}";

    public SirePropuesta Propuesta { get; set; } = null!;
}

public class ListaComprobantes : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid EmpresaId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Origen { get; set; } = "SIRE"; // SIRE | Excel | Manual
    public string? Periodo { get; set; }
    public int TotalItems { get; set; }
    public string ItemsJson { get; set; } = "[]";

    public Empresa Empresa { get; set; } = null!;
}

public class ValidacionLote : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid EmpresaId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Origen { get; set; } = "Individual"; // Individual | SirePropuesta | Lista | Excel
    public Guid? OrigenId { get; set; }
    public int TotalItems { get; set; }
    public int Procesados { get; set; }
    public int Validos { get; set; }
    public int NoValidos { get; set; }
    public int ConError { get; set; }
    public EstadoJob Estado { get; set; } = EstadoJob.Pendiente;
    public string? MensajeError { get; set; }
    public string ResultadosJson { get; set; } = "[]";
    public DateTime? CompletadoUtc { get; set; }

    public Empresa Empresa { get; set; } = null!;
}
