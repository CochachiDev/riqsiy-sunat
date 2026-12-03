using RiqsiySunat.Domain.Common;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Domain.Entities;

public class ProcesoJob : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid EmpresaId { get; set; }
    public string TipoJob { get; set; } = "DescargaMasivaCpe";
    public string Nombre { get; set; } = string.Empty;
    public string Origen { get; set; } = "Manual"; // Individual | SirePropuesta | Lista | Manual
    public Guid? OrigenId { get; set; }
    public EstadoJob Estado { get; set; } = EstadoJob.Pendiente;
    public int TotalItems { get; set; }
    public int Procesados { get; set; }
    public int Exitosos { get; set; }
    public int Fallidos { get; set; }
    public int DesdeCache { get; set; }
    public string? ResultadoStorageKey { get; set; }
    public int CreditosConsumidos { get; set; }
    public string? MensajeError { get; set; }
    public string DetalleJson { get; set; } = "[]";
    public DateTime? CompletadoUtc { get; set; }

    public Empresa Empresa { get; set; } = null!;
}

public class CpeArchivo : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid EmpresaId { get; set; }
    public string CpeKey { get; set; } = string.Empty; // {rucEmisor}-{tipo}-{serie}-{numeroSinCeros}-{rol}
    public string RucEmisor { get; set; } = string.Empty;
    public string TipoCpe { get; set; } = string.Empty;
    public string Serie { get; set; } = string.Empty;
    public string Numero { get; set; } = string.Empty;
    public string Rol { get; set; } = "2"; // 2 = Receptor (Compras), 1 = Emisor (Ventas)
    public string? XmlStorageKey { get; set; }
    public string? CdrStorageKey { get; set; }
    public string? PdfStorageKey { get; set; }
    public string MetadataJson { get; set; } = "{}";
    public DateTime DescargadoUtc { get; set; } = DateTime.UtcNow;

    public Empresa Empresa { get; set; } = null!;
}
