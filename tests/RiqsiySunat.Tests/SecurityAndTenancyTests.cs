using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RiqsiySunat.Application.Auth;
using RiqsiySunat.Application.Empresas;
using RiqsiySunat.Contracts.Auth;
using RiqsiySunat.Contracts.Empresas;
using RiqsiySunat.Infrastructure.Persistence;
using RiqsiySunat.Infrastructure.Security;
using RiqsiySunat.Infrastructure.Services;
using RiqsiySunat.Infrastructure.Tenant;

namespace RiqsiySunat.Tests;

public class SecurityAndTenancyTests
{
    private static IConfiguration BuildTestConfig()
    {
        var keyBytes = RandomNumberGenerator.GetBytes(32);
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "SuperSecureTestKey_AtLeast32CharsLong_2026!",
                ["Jwt:Issuer"] = "RiqsiySunat.Test",
                ["Jwt:Audience"] = "RiqsiySunat.TestWeb",
                ["Jwt:ExpiryMinutes"] = "15",
                ["Vault:MasterKey"] = Convert.ToBase64String(keyBytes)
            })
            .Build();
    }

    [Fact]
    public void AesGcmVault_EncryptsWithUniqueNonce_AndDetectsTampering()
    {
        var vault = new AesGcmSecretVault(BuildTestConfig());
        const string claveSol = "ClaveSolSecreta2026!";

        var enc1 = vault.Encrypt(claveSol);
        var enc2 = vault.Encrypt(claveSol);

        Assert.NotEqual(claveSol, enc1);
        Assert.NotEqual(enc1, enc2); // Nonce aleatorio por cifrado
        Assert.Equal(claveSol, vault.Decrypt(enc1));
        Assert.Equal(claveSol, vault.Decrypt(enc2));

        // Alterar payload debe fallar autenticación GCM
        var tampered = enc1[..^4] + "AAAA";
        Assert.ThrowsAny<CryptographicException>(() => vault.Decrypt(tampered));
    }

    [Fact]
    public void SecurityServices_FailFast_WhenSecretsAreMissing()
    {
        var emptyConfig = new ConfigurationBuilder().Build();
        Assert.Throws<InvalidOperationException>(() => new JwtTokenGenerator(emptyConfig));
        Assert.Throws<InvalidOperationException>(() => new AesGcmSecretVault(emptyConfig));
    }

    [Fact]
    public async Task MultiTenantIsolation_BlocksCrossTenantEmpresaAccess()
    {
        var dbName = Guid.NewGuid().ToString();
        var config = BuildTestConfig();
        var vault = new AesGcmSecretVault(config);

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var ctxA = new TenantContext();
        ctxA.SetContext(tenantA);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(dbName).Options;

        await using (var dbA = new AppDbContext(options, ctxA))
        {
            dbA.Tenants.Add(new RiqsiySunat.Domain.Entities.Tenant { Id = tenantA, Nombre = "Estudio A", Slug = "estudio-a", MaxEmpresas = 10 });
            dbA.Tenants.Add(new RiqsiySunat.Domain.Entities.Tenant { Id = tenantB, Nombre = "Estudio B", Slug = "estudio-b", MaxEmpresas = 10 });
            await dbA.SaveChangesAsync();

            var svcA = new EmpresaService(dbA, ctxA, vault, new AuditService(dbA, NullLogger<AuditService>.Instance));
            var (created, err) = await svcA.CreateAsync(new CreateEmpresaRequest(
                "20607652105", "EMPRESA TENANT A S.A.C.", "a@test.pe", "USERA", "PASSA", null, null, null, null));
            Assert.Null(err);
            Assert.NotNull(created);
        }

        // Tenant B no puede ver empresas de Tenant A
        var ctxB = new TenantContext();
        ctxB.SetContext(tenantB);
        await using (var dbB = new AppDbContext(options, ctxB))
        {
            var svcB = new EmpresaService(dbB, ctxB, vault, new AuditService(dbB, NullLogger<AuditService>.Instance));
            var listB = await svcB.GetAllAsync(null);
            Assert.Empty(listB);
        }
    }

    [Fact]
    public async Task AuthService_RotatesRefreshTokens_AndDetectsTokenTheft()
    {
        var dbName = Guid.NewGuid().ToString();
        var config = BuildTestConfig();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(dbName).Options;
        var tenantCtx = new TenantContext();

        await using var db = new AppDbContext(options, tenantCtx);
        var auth = new AuthService(
            db,
            new PasswordHasher(),
            new JwtTokenGenerator(config),
            new AuditService(db, NullLogger<AuditService>.Instance),
            NullLogger<AuthService>.Instance);

        var (reg, regErr) = await auth.RegisterTenantAsync(new RegisterTenantRequest(
            "Estudio Contable Prueba", "Carlos", "Quispe", "carlos@estudio.pe", "999888777", "Passw0rd!2026"), "127.0.0.1");

        Assert.Null(regErr);
        Assert.NotNull(reg);
        var token1 = reg!.RefreshToken;

        // Rotación legítima: token1 -> token2
        var (ref1, refErr1) = await auth.RefreshTokenAsync(token1, "127.0.0.1");
        Assert.Null(refErr1);
        Assert.NotNull(ref1);
        var token2 = ref1!.RefreshToken;
        Assert.NotEqual(token1, token2);

        // Robo simulado: atacante intenta reusar token1 ya revocado
        var (stolenAttempt, stolenErr) = await auth.RefreshTokenAsync(token1, "10.0.0.99");
        Assert.Null(stolenAttempt);
        Assert.NotNull(stolenErr);

        // Como se revocó toda la familia, token2 ahora también debe quedar invalidado
        var (afterTheft, afterErr) = await auth.RefreshTokenAsync(token2, "127.0.0.1");
        Assert.Null(afterTheft);
        Assert.NotNull(afterErr);
    }
}
