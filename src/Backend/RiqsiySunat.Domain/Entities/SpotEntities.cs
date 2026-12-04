using RiqsiySunat.Domain.Common;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Domain.Entities;

public class SpotConsulta : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid EmpresaId { get; set; }
    public TipoSpot TipoSpot { get; set; } = TipoSpot.Detracciones;
    public string RolContribuyente { get; set; } = "Sujeto"; // Sujeto | Agente
    public DateOnly FechaInicio { get; set; }
    public DateOnly FechaFin { get; set; }
    public EstadoJob Estado { get; set; } = EstadoJob.Pendiente;
    public int TotalVentanas { get; set; }
    public int TotalRegistros { get; set; }
    public decimal MontoTotal { get; set; }
    public string? MensajeError { get; set; }
    public string DatosJson { get; set; } = "[]";
    public DateTime? ConsultadoUtc { get; set; }

    public Empresa Empresa { get; set; } = null!;
}
