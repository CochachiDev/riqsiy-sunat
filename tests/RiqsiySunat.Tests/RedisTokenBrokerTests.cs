using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Infrastructure.Security;
using RiqsiySunat.Infrastructure.Sunat;
using StackExchange.Redis;

namespace RiqsiySunat.Tests;

public class RedisTokenBrokerTests
{
    private sealed class FakeAutomationEngine : ISunatAutomationEngine
    {
        private int _loginCalls;
        public int LoginCalls => _loginCalls;

        public async Task<SunatSessionPayload> LoginAndCaptureSessionAsync(
            string ruc,
            string usuarioSol,
            string claveSol,
            Func<int, string, Task>? onProgress = null,
            CancellationToken ct = default)
        {
            Interlocked.Increment(ref _loginCalls);
            await Task.Delay(300, ct); // Simula latencia de Playwright
            return new SunatSessionPayload(
                ruc,
                "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ0ZXN0In0.sig_" + Guid.NewGuid().ToString("N"),
                [new SunatCookieData("TS012345", "cookie_secret_value", ".sunat.gob.pe", "/", null, true, true, "Lax")],
                "Primario",
                DateTime.UtcNow,
                DateTime.UtcNow.AddMinutes(45));
        }

        public Task<SunatApiCredentialsResult> HarvestApiCredentialsAsync(
            string ruc, string usuarioSol, string claveSol, bool obtenerSire, bool obtenerCpe,
            Func<int, string, Task>? onProgress = null, CancellationToken ct = default)
            => Task.FromResult(new SunatApiCredentialsResult(true, "id", "sec", "id2", "sec2", "Primario", null));
    }

    private static AesGcmSecretVault CreateVault()
    {
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var cfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Vault:MasterKey"] = key })
            .Build();
        return new AesGcmSecretVault(cfg);
    }

    [Fact]
    public async Task RedisTokenBroker_IsolatesTenants_EncryptsPayload_AndDeduplicatesConcurrentLogins()
    {
        using var redis = await ConnectionMultiplexer.ConnectAsync("localhost:6380");
        var vault = CreateVault();
        var engine = new FakeAutomationEngine();
        var broker = new RedisTokenBroker(redis, vault, engine, NullLogger<RedisTokenBroker>.Instance);

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        const string ruc = "20607652105";

        try
        {
            // 5 llamadas concurrentes para el mismo (TenantA, RUC) deben ejecutar exactamente 1 login gracias al Lock distribuido
            var tasks = Enumerable.Range(0, 5)
                .Select(_ => broker.GetOrAcquireSessionAsync(tenantA, ruc, "USER", "PASS"))
                .ToArray();

            var results = await Task.WhenAll(tasks);

            Assert.Equal(1, engine.LoginCalls);
            Assert.All(results, r => Assert.Equal(results[0].BearerToken, r.BearerToken));

            // Verificar que en Redis el valor está cifrado AES-256-GCM y NO expone el JWT ni cookies en texto plano
            var rawRedisVal = (await redis.GetDatabase().StringGetAsync(RedisTokenBroker.BuildSessionKey(tenantA, ruc))).ToString();
            Assert.StartsWith("v1:", rawRedisVal);
            Assert.DoesNotContain("eyJhbGciOiJIUzI1NiJ9", rawRedisVal);
            Assert.DoesNotContain("cookie_secret_value", rawRedisVal);

            // Aislamiento Multi-Tenant: Tenant B no ve la sesión de Tenant A aunque sea el mismo RUC
            var sessionB = await broker.GetCachedSessionAsync(tenantB, ruc);
            Assert.Null(sessionB);
        }
        finally
        {
            await broker.InvalidateSessionAsync(tenantA, ruc);
            await broker.InvalidateSessionAsync(tenantB, ruc);
        }
    }
}
