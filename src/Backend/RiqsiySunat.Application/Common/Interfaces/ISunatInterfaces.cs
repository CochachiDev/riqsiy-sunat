using RiqsiySunat.Contracts.Sunat;

namespace RiqsiySunat.Application.Common.Interfaces;

public record SunatCookieData(
    string Name,
    string Value,
    string Domain,
    string Path,
    double? Expires,
    bool HttpOnly,
    bool Secure,
    string? SameSite);

public record SunatSessionPayload(
    string Ruc,
    string BearerToken,
    IReadOnlyList<SunatCookieData> Cookies,
    string TipoUsuarioSol,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc)
{
    public bool IsExpired => DateTime.UtcNow >= ExpiresAtUtc;
}

public record SunatApiCredentialsResult(
    bool Exito,
    string? SireClientId,
    string? SireClientSecret,
    string? CpeClientId,
    string? CpeClientSecret,
    string? TipoUsuarioSol,
    string? MensajeError);

public interface ISunatTokenBroker
{
    Task<SunatSessionPayload?> GetCachedSessionAsync(Guid tenantId, string ruc, CancellationToken ct = default);
    Task<SunatSessionPayload> GetOrAcquireSessionAsync(
        Guid tenantId,
        string ruc,
        string usuarioSol,
        string claveSol,
        bool forceRefresh = false,
        Func<int, string, Task>? onProgress = null,
        CancellationToken ct = default);
    Task InvalidateSessionAsync(Guid tenantId, string ruc, CancellationToken ct = default);
}

public interface ISunatAutomationEngine
{
    Task<SunatSessionPayload> LoginAndCaptureSessionAsync(
        string ruc,
        string usuarioSol,
        string claveSol,
        Func<int, string, Task>? onProgress = null,
        CancellationToken ct = default);

    Task<SunatApiCredentialsResult> HarvestApiCredentialsAsync(
        string ruc,
        string usuarioSol,
        string claveSol,
        bool obtenerSire,
        bool obtenerCpe,
        Func<int, string, Task>? onProgress = null,
        CancellationToken ct = default);
}

public interface ISunatProgressPublisher
{
    Task PublishAsync(SunatJobProgressEvent evt, CancellationToken ct = default);
}
