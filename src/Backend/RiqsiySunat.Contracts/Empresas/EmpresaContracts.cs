namespace RiqsiySunat.Contracts.Empresas;

public record CreateEmpresaRequest(
    string Ruc,
    string RazonSocial,
    string? CorreoNotificacion,
    string UsuarioSol,
    string ClaveSol,
    string? SireClientId,
    string? SireClientSecret,
    string? CpeClientId,
    string? CpeClientSecret);

public record UpdateEmpresaRequest(
    string RazonSocial,
    string? CorreoNotificacion,
    string? UsuarioSol,
    string? ClaveSol,
    string? SireClientId,
    string? SireClientSecret,
    string? CpeClientId,
    string? CpeClientSecret,
    bool Activa,
    bool EsFavorita);

public record EmpresaDto(
    Guid Id,
    string Ruc,
    string RazonSocial,
    string? CorreoNotificacion,
    string TipoUsuarioSol,
    bool CredencialesValidas,
    bool SireConfigurado,
    bool CpeConfigurado,
    bool Activa,
    bool EsFavorita,
    DateTime? UltimaValidacionUtc,
    DateTime CreatedAt);

public record DashboardSummaryDto(
    string TenantNombre,
    string PlanCodigo,
    string EstadoTenant,
    int CreditosDisponibles,
    int EmpresasActivas,
    int EmpresasTotal,
    int EmpresasConSire,
    int EmpresasConCpe,
    IReadOnlyList<CreditoMovimientoDto> UltimosMovimientos);

public record CreditoMovimientoDto(
    Guid Id,
    int Cantidad,
    int SaldoResultante,
    string Modulo,
    string Descripcion,
    DateTime CreatedAt);

public record RucLookupDto(
    string Ruc,
    string RazonSocial,
    string? Estado,
    string? Condicion,
    string? TipoContribuyente);
