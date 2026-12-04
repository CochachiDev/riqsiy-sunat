using RiqsiySunat.Contracts.Empresas;

namespace RiqsiySunat.Contracts.Planes;

public record PlanSuscripcionDto(
    Guid Id,
    string Codigo,
    string Nombre,
    string Descripcion,
    decimal PrecioMensualSoles,
    int DuracionDias,
    int MaxEmpresas,
    int MaxUsuarios,
    int MaxTareasProgramadas,
    int MaxComprobantesPorLote,
    int CreditosMensuales,
    string FeatureFlagsJson,
    bool EsPublico,
    bool Destacado,
    int Orden,
    bool Activo);

public record SuscripcionPagoDto(
    Guid Id,
    Guid TenantId,
    string? TenantNombre,
    string PlanCodigo,
    decimal MontoSoles,
    string MetodoPago,
    string? ReferenciaOperacion,
    int Meses,
    int CreditosOtorgados,
    string? Notas,
    DateTime CreatedAt);

public record PlataformaConfigDto(
    bool RegistroPublicoHabilitado,
    int DiasTrial,
    string WhatsappVentas,
    string NombreContactoVentas,
    string InstruccionesPago);

public record MiPlanSummaryDto(
    string TenantNombre,
    string PlanCodigo,
    string PlanNombre,
    string Estado,
    DateTime? SubscriptionEndsAtUtc,
    int DiasRestantes,
    bool EstaVencido,
    int EmpresasUsadas,
    int MaxEmpresas,
    int UsuariosUsados,
    int MaxUsuarios,
    int TareasUsadas,
    int MaxTareasProgramadas,
    int MaxComprobantesPorLote,
    int CreditosDisponibles,
    string FeatureFlagsJson,
    string WhatsappVentas,
    string NombreContactoVentas,
    string InstruccionesPago,
    IReadOnlyList<PlanSuscripcionDto> PlanesDisponibles,
    IReadOnlyList<CreditoMovimientoDto> UltimosMovimientos,
    IReadOnlyList<SuscripcionPagoDto> HistorialPagos);

public record UpdatePlanRequest(
    string Nombre,
    string Descripcion,
    decimal PrecioMensualSoles,
    int DuracionDias,
    int MaxEmpresas,
    int MaxUsuarios,
    int MaxTareasProgramadas,
    int MaxComprobantesPorLote,
    int CreditosMensuales,
    string FeatureFlagsJson,
    bool EsPublico,
    bool Destacado,
    int Orden,
    bool Activo);

public record UpdatePlataformaConfigRequest(
    bool RegistroPublicoHabilitado,
    int DiasTrial,
    string WhatsappVentas,
    string NombreContactoVentas,
    string InstruccionesPago);

public record RenovarPlanTenantRequest(
    string PlanCodigo,
    int Meses,
    decimal MontoSoles,
    string MetodoPago,
    string? ReferenciaOperacion,
    string? Notas,
    bool SumarCreditosDelPlan = true);
