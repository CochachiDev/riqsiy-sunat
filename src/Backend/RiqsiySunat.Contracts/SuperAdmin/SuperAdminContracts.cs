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
    DateTime CreatedAt);

public record UpdateTenantGovernanceRequest(
    string PlanCodigo,
    string Estado,
    string FeatureFlagsJson);

public record AdjustCreditsRequest(
    int Cantidad,
    string Motivo);
