namespace RiqsiySunat.Contracts.SuperAdmin;

public record TenantAdminDto(
    Guid Id,
    string Nombre,
    string Slug,
    string PlanCodigo,
    string Estado,
    int CreditosDisponibles,
    string FeatureFlagsJson,
    int TotalEmpresas,
    int TotalUsuarios,
    DateTime CreatedAt,
    int MaxEmpresas = 3,
    int MaxUsuarios = 1,
    int MaxTareasProgramadas = 0,
    int MaxComprobantesPorLote = 20,
    DateTime? SubscriptionEndsAtUtc = null,
    int TotalTareasProgramadas = 0,
    string? OwnerNombre = null,
    string? OwnerEmail = null,
    string? OwnerTelefono = null);

public record UpdateTenantGovernanceRequest(
    string PlanCodigo,
    string Estado,
    string FeatureFlagsJson,
    int? MaxEmpresas = null,
    int? MaxUsuarios = null,
    int? MaxTareasProgramadas = null,
    int? MaxComprobantesPorLote = null,
    DateTime? SubscriptionEndsAtUtc = null);

public record AdjustCreditsRequest(
    int Cantidad,
    string Motivo);
