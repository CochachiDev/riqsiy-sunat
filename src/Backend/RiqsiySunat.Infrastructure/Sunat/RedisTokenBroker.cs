using System.Text.Json;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using StackExchange.Redis;

namespace RiqsiySunat.Infrastructure.Sunat;

/// <summary>
/// Token Broker multi-tenant sobre Redis:
/// - Aislamiento estricto por clave: tenant:{tenantId}:sunat:session:{ruc}
/// - Payload cifrado con AES-256-GCM en reposo (ISecretVault)
/// - Lock distribuido por (TenantId, RUC) con liberación atómica Lua para evitar múltiples logins simultáneos
/// </summary>
public class RedisTokenBroker : ISunatTokenBroker
{
    private const string ReleaseLockLua = """
        if redis.call('get', KEYS[1]) == ARGV[1] then
            return redis.call('del', KEYS[1])
        else
            return 0
        end
        """;

    private static readonly TimeSpan LockTtl = TimeSpan.FromSeconds(75);
    private static readonly TimeSpan LockWaitTimeout = TimeSpan.FromSeconds(65);
    private readonly IConnectionMultiplexer _redis;
    private readonly ISecretVault _vault;
    private readonly ISunatAutomationEngine _automation;
    private readonly ILogger<RedisTokenBroker> _logger;

    public RedisTokenBroker(
        IConnectionMultiplexer redis,
        ISecretVault vault,
        ISunatAutomationEngine automation,
        ILogger<RedisTokenBroker> logger)
    {
        _redis = redis;
        _vault = vault;
        _automation = automation;
        _logger = logger;
    }

    public static string BuildSessionKey(Guid tenantId, string ruc)
        => $"tenant:{tenantId:N}:sunat:session:{ruc.Trim()}";

    public static string BuildLockKey(Guid tenantId, string ruc)
        => $"tenant:{tenantId:N}:sunat:lock:{ruc.Trim()}";

    public async Task<SunatSessionPayload?> GetCachedSessionAsync(Guid tenantId, string ruc, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = BuildSessionKey(tenantId, ruc);
        var encrypted = await db.StringGetAsync(key);

        if (encrypted.IsNullOrEmpty)
            return null;

        try
        {
            var json = _vault.Decrypt(encrypted!);
            var payload = JsonSerializer.Deserialize<SunatSessionPayload>(json);
            if (payload is null || payload.IsExpired || string.IsNullOrWhiteSpace(payload.BearerToken))
            {
                await db.KeyDeleteAsync(key);
                return null;
            }
            return payload;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Sesión corrupta o clave rotada en Redis para Tenant={TenantId} RUC={Ruc}. Se invalidará.", tenantId, ruc);
            await db.KeyDeleteAsync(key);
            return null;
        }
    }

    public async Task<SunatSessionPayload> GetOrAcquireSessionAsync(
        Guid tenantId,
        string ruc,
        string usuarioSol,
        string claveSol,
        bool forceRefresh = false,
        Func<int, string, Task>? onProgress = null,
        CancellationToken ct = default)
    {
        var cleanRuc = ruc.Trim();

        if (!forceRefresh)
        {
            var cached = await GetCachedSessionAsync(tenantId, cleanRuc, ct);
            if (cached is not null)
            {
                _logger.LogInformation("Sesión SUNAT reutilizada desde Redis Token Broker (Tenant={TenantId}, RUC={Ruc}, Expira={Exp}).",
                    tenantId, cleanRuc, cached.ExpiresAtUtc);
                if (onProgress is not null)
                    await onProgress(90, "Sesión activa recuperada de caché segura.");
                return cached;
            }
        }

        var db = _redis.GetDatabase();
        var lockKey = BuildLockKey(tenantId, cleanRuc);
        var lockToken = Guid.NewGuid().ToString("N");
        var acquired = false;
        var deadline = DateTime.UtcNow.Add(LockWaitTimeout);

        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();

            acquired = await db.StringSetAsync(lockKey, lockToken, LockTtl, When.NotExists);
            if (acquired)
                break;

            // Otro worker está autenticando este mismo RUC; esperar y revisar caché
            if (onProgress is not null)
                await onProgress(15, "Esperando autenticación en curso para esta empresa...");

            await Task.Delay(750, ct);

            if (!forceRefresh)
            {
                var freshlyCached = await GetCachedSessionAsync(tenantId, cleanRuc, ct);
                if (freshlyCached is not null)
                    return freshlyCached;
            }
        }

        if (!acquired)
            throw new TimeoutException($"No se pudo adquirir el lock de sesión SUNAT para el RUC {cleanRuc} tras esperar {LockWaitTimeout.TotalSeconds:0}s.");

        try
        {
            // Double-check tras obtener el lock
            if (!forceRefresh)
            {
                var doubleChecked = await GetCachedSessionAsync(tenantId, cleanRuc, ct);
                if (doubleChecked is not null)
                    return doubleChecked;
            }

            var session = await _automation.LoginAndCaptureSessionAsync(cleanRuc, usuarioSol, claveSol, onProgress, ct);

            var ttl = session.ExpiresAtUtc - DateTime.UtcNow;
            if (ttl < TimeSpan.FromMinutes(5)) ttl = TimeSpan.FromMinutes(45);
            if (ttl > TimeSpan.FromMinutes(55)) ttl = TimeSpan.FromMinutes(55);

            var serialized = JsonSerializer.Serialize(session);
            var encrypted = _vault.Encrypt(serialized);

            await db.StringSetAsync(BuildSessionKey(tenantId, cleanRuc), encrypted, ttl);
            _logger.LogInformation("Sesión SUNAT cifrada y guardada en Redis (Tenant={TenantId}, RUC={Ruc}, TTL={TtlMin:0}m).",
                tenantId, cleanRuc, ttl.TotalMinutes);

            return session;
        }
        finally
        {
            await db.ScriptEvaluateAsync(ReleaseLockLua, [lockKey], [lockToken]);
        }
    }

    public async Task InvalidateSessionAsync(Guid tenantId, string ruc, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        await db.KeyDeleteAsync(BuildSessionKey(tenantId, ruc));
    }
}
