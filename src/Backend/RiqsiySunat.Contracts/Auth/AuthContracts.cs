namespace RiqsiySunat.Contracts.Auth;

public record RegisterTenantRequest(
    string NombreEstudio,
    string Nombres,
    string Apellidos,
    string Email,
    string? Telefono,
    string Password);

public record LoginRequest(
    string Email,
    string Password);

public record RefreshTokenRequest(
    string RefreshToken);

public record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTime AccessTokenExpiresAtUtc,
    UserProfileDto Usuario);

public record UserProfileDto(
    Guid Id,
    Guid TenantId,
    string TenantNombre,
    string TenantPlan,
    string TenantEstado,
    int CreditosDisponibles,
    string Nombres,
    string Apellidos,
    string Email,
    bool IsPlatformAdmin,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permisos,
    DateTime? SubscriptionEndsAtUtc = null,
    int MaxEmpresas = 3,
    int MaxTareasProgramadas = 0,
    int MaxComprobantesPorLote = 20);
