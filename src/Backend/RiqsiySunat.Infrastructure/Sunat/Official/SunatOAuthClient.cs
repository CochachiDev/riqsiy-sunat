using System.Text.Json;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using StackExchange.Redis;

namespace RiqsiySunat.Infrastructure.Sunat.Official;

/// <summary>
/// Cliente OAuth2 oficial de SUNAT (api-seguridad.sunat.gob.pe) con caché cifrada AES-256-GCM en Redis
/// aislada por tenant: tenant:{tenantId}:sunat:oauth:{scope}:{ruc}
/// </summary>
public class SunatOAuthClient : ISunatOAuthClient
{
    public const string SireScopeKey = "sire";
    public const string CpeScopeKey = "cpe";

    private const string SireScopeUrl = "https://api-sire.sunat.gob.pe";
    private const string CpeScopeUrl = "https://api.sunat.gob.pe/v1/contribuyente/contribuyentes";

    private readonly IHttpClientFactory _httpFactory;
    private readonly IConnectionMultiplexer _redis;
    private readonly ISecretVault _vault;
    private readonly ILogger<SunatOAuthClient> _logger;

    public SunatOAuthClient(
        IHttpClientFactory httpFactory,
        IConnectionMultiplexer redis,
        ISecretVault vault,
        ILogger<SunatOAuthClient> logger)
    {
        _httpFactory = httpFactory;
        _redis = redis;
        _vault = vault;
        _logger = logger;
    }

    public static string BuildCacheKey(Guid tenantId, string scopeKey, string ruc)
        => $"tenant:{tenantId:N}:sunat:oauth:{scopeKey.ToLowerInvariant()}:{ruc.Trim()}";

    public static string BuildTokenUrl(string scopeKey, string clientId)
    {
        var segment = string.Equals(scopeKey, CpeScopeKey, StringComparison.OrdinalIgnoreCase)
            ? "clientesextranet"
            : "clientessol";
        return $"https://api-seguridad.sunat.gob.pe/v1/{segment}/{Uri.EscapeDataString(clientId.Trim())}/oauth2/token/";
    }

    public Task<string> GetSireAccessTokenAsync(
        Guid tenantId,
        string ruc,
        string usuarioSol,
        string claveSol,
        string clientId,
        string clientSecret,
        bool forceRefresh = false,
        CancellationToken ct = default)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["scope"] = SireScopeUrl,
            ["client_id"] = clientId.Trim(),
            ["client_secret"] = clientSecret.Trim(),
            ["username"] = $"{ruc.Trim()}{usuarioSol.Trim()}",
            ["password"] = claveSol.Trim()
        };

        return GetOrFetchTokenAsync(tenantId, SireScopeKey, ruc, clientId, form, forceRefresh, ct);
    }

    public Task<string> GetCpeAccessTokenAsync(
        Guid tenantId,
        string ruc,
        string clientId,
        string clientSecret,
        bool forceRefresh = false,
        CancellationToken ct = default)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["scope"] = CpeScopeUrl,
            ["client_id"] = clientId.Trim(),
            ["client_secret"] = clientSecret.Trim()
        };

        return GetOrFetchTokenAsync(tenantId, CpeScopeKey, ruc, clientId, form, forceRefresh, ct);
    }

    public async Task InvalidateOAuthTokenAsync(Guid tenantId, string scopeKey, string ruc, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        await db.KeyDeleteAsync(BuildCacheKey(tenantId, scopeKey, ruc));
    }

    private async Task<string> GetOrFetchTokenAsync(
        Guid tenantId,
        string scopeKey,
        string ruc,
        string clientId,
        Dictionary<string, string> formFields,
        bool forceRefresh,
        CancellationToken ct)
    {
        var db = _redis.GetDatabase();
        var cacheKey = BuildCacheKey(tenantId, scopeKey, ruc);

        if (!forceRefresh)
        {
            var cached = await db.StringGetAsync(cacheKey);
            if (!cached.IsNullOrEmpty)
            {
                try
                {
                    var plainToken = _vault.Decrypt(cached!);
                    if (!string.IsNullOrWhiteSpace(plainToken))
                        return plainToken;
                }
                catch
                {
                    await db.KeyDeleteAsync(cacheKey);
                }
            }
        }

        var url = BuildTokenUrl(scopeKey, clientId);
        var http = _httpFactory.CreateClient("SunatOfficial");

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent(formFields)
        };

        using var res = await http.SendAsync(req, ct);
        var body = await res.Content.ReadAsStringAsync(ct);

        if (!res.IsSuccessStatusCode || string.IsNullOrWhiteSpace(body))
        {
            _logger.LogWarning(
                "Error OAuth2 SUNAT ({Scope}) URL={Url} para RUC={Ruc} HTTP {Status}: {Body}",
                scopeKey, url, ruc, (int)res.StatusCode, body.Length > 300 ? body[..300] : (string.IsNullOrWhiteSpace(body) ? "<empty>" : body));

            var msg = ExtractOAuthErrorMessage(body, scopeKey);
            throw new InvalidOperationException(msg);
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            _logger.LogWarning("Respuesta OAuth2 SUNAT no-JSON ({Scope}) para RUC={Ruc}: {Body}",
                scopeKey, ruc, body.Length > 200 ? body[..200] : body);
            throw new InvalidOperationException(ExtractOAuthErrorMessage(body, scopeKey));
        }

        using (doc)
        {
            var accessToken = doc.RootElement.TryGetProperty("access_token", out var tokProp)
                ? tokProp.GetString()
                : null;

            if (string.IsNullOrWhiteSpace(accessToken))
                throw new InvalidOperationException("SUNAT no devolvió un token de acceso válido.");

            var expiresIn = doc.RootElement.TryGetProperty("expires_in", out var expProp) && expProp.TryGetInt32(out var secs)
                ? secs
                : 3600;

            var ttlSeconds = Math.Clamp(expiresIn - 120, 60, 3300);
            var encrypted = _vault.Encrypt(accessToken);
            await db.StringSetAsync(cacheKey, encrypted, TimeSpan.FromSeconds(ttlSeconds));

            _logger.LogInformation("Token OAuth2 SUNAT ({Scope}) obtenido y cifrado en Redis para RUC={Ruc} (TTL={Ttl}s).",
                scopeKey, ruc, ttlSeconds);

            return accessToken;
        }
    }

    private static string ExtractOAuthErrorMessage(string body, string scopeKey)
    {
        var label = scopeKey == SireScopeKey ? "SIRE" : "Validación CPE";
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error_description", out var desc) && !string.IsNullOrWhiteSpace(desc.GetString()))
                return $"SUNAT rechazó la autenticación de {label}: {desc.GetString()}";
            if (doc.RootElement.TryGetProperty("msg", out var msg) && !string.IsNullOrWhiteSpace(msg.GetString()))
                return $"SUNAT rechazó la autenticación de {label}: {msg.GetString()}";
        }
        catch { /* ignore */ }

        return $"No se pudo autenticar con el servicio oficial de {label} en SUNAT. Verifica las credenciales configuradas de la empresa.";
    }
}
