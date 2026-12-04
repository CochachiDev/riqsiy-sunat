using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RiqsiySunat.Application.Auth;
using RiqsiySunat.Application.Empresas;
using RiqsiySunat.Application.Planes;
using RiqsiySunat.Contracts.Auth;
using RiqsiySunat.Contracts.Empresas;
using RiqsiySunat.Contracts.Planes;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;
using RiqsiySunat.Infrastructure.Persistence;
using RiqsiySunat.Infrastructure.Security;
using RiqsiySunat.Infrastructure.Services;
using RiqsiySunat.Infrastructure.Tenant;

namespace RiqsiySunat.Tests;

public class Sprint7PlanesTests
{
    private static IConfiguration BuildTestConfig()
    {
        var keyBytes = RandomNumberGenerator.GetBytes(32);
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "Sprint7SuperSecureTestKey_AtLeast32CharsLong!",
                ["Jwt:Issuer"] = "RiqsiySunat.Test",
                ["Jwt:Audience"] = "RiqsiySunat.TestWeb",
                ["Jwt:ExpiryMinutes"] = "15",
                ["Vault:MasterKey"] = Convert.ToBase64String(keyBytes)
            })
            .Build();
    }

    private static AppDbContext CreateDb(string dbName, TenantContext ctx)
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new AppDbContext(opts, ctx);
    }

    [Fact]
    public async Task RegisterTenant_GrantsConfiguredTrialQuotas_15Days_3Empresas_100Credits_SpotEnabled()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var ctx = new TenantContext();
        await using var db = CreateDb(dbName, ctx);
        var cfg = BuildTestConfig();
        var audit = new AuditService(db, NullLogger<AuditService>.Instance);
        var planService = new PlanSuscripcionService(db, ctx, audit);
        await planService.EnsureSeedDataAsync();

        var auth = new AuthService(db, new PasswordHasher(), new JwtTokenGenerator(cfg), audit, NullLogger<AuthService>.Instance);
        var (res, err) = await auth.RegisterTenantAsync(
            new RegisterTenantRequest("Estudio Demo SAC", "Ana", "Gomez", "ana@estudiodemo.pe", "999888777", "ClaveSegura123!"),
            "127.0.0.1");

        Assert.Null(err);
        Assert.NotNull(res);
        Assert.Equal("TRIAL", res.Usuario.TenantPlan);
        Assert.Equal("Trial", res.Usuario.TenantEstado);
        Assert.Equal(100, res.Usuario.CreditosDisponibles);
        Assert.Equal(3, res.Usuario.MaxEmpresas);
        Assert.Equal(0, res.Usuario.MaxTareasProgramadas);
        Assert.Equal(20, res.Usuario.MaxComprobantesPorLote);
        Assert.NotNull(res.Usuario.SubscriptionEndsAtUtc);
        Assert.InRange((res.Usuario.SubscriptionEndsAtUtc!.Value - DateTime.UtcNow).TotalDays, 14.5, 15.5);

        // Verificar que SPOT está habilitado en Trial
        ctx.SetContext(res.Usuario.TenantId, res.Usuario.Id);
        var guard = new TenantFeatureGuard(db, ctx);
        var (spotAllowed, spotErr) = await guard.EnsureModuleEnabledAsync("spot");
        Assert.True(spotAllowed);
        Assert.Null(spotErr);
    }

    [Fact]
    public async Task RegisterTenant_RejectsDisposableEmails()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var ctx = new TenantContext();
        await using var db = CreateDb(dbName, ctx);
        var cfg = BuildTestConfig();
        var auth = new AuthService(db, new PasswordHasher(), new JwtTokenGenerator(cfg), new AuditService(db, NullLogger<AuditService>.Instance), NullLogger<AuthService>.Instance);

        var (res, err) = await auth.RegisterTenantAsync(
            new RegisterTenantRequest("Spam Estudio", "Bot", "User", "fake123@yopmail.com", null, "ClaveSegura123!"),
            "127.0.0.1");

        Assert.Null(res);
        Assert.NotNull(err);
        Assert.Contains("temporales", err, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task EmpresaService_EnforcesMaxEmpresas_AndTrialAntiMultiAccountRucLock()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var cfg = BuildTestConfig();
        var vault = new AesGcmSecretVault(cfg);

        // Tenant A (Trial, MaxEmpresas = 3)
        var ctxA = new TenantContext();
        await using var dbA = CreateDb(dbName, ctxA);
        var tenantA = new Tenant
        {
            Nombre = "Trial A",
            Slug = "trial-a",
            PlanCodigo = "TRIAL",
            Estado = TenantStatus.Trial,
            MaxEmpresas = 3,
            SubscriptionEndsAtUtc = DateTime.UtcNow.AddDays(15)
        };
        var tenantB = new Tenant
        {
            Nombre = "Trial B",
            Slug = "trial-b",
            PlanCodigo = "TRIAL",
            Estado = TenantStatus.Trial,
            MaxEmpresas = 3,
            SubscriptionEndsAtUtc = DateTime.UtcNow.AddDays(15)
        };
        var tenantPro = new Tenant
        {
            Nombre = "Estudio Pro",
            Slug = "pro-c",
            PlanCodigo = "ESTUDIO_PRO",
            Estado = TenantStatus.Active,
            MaxEmpresas = 50,
            SubscriptionEndsAtUtc = DateTime.UtcNow.AddDays(30)
        };
        dbA.Tenants.AddRange(tenantA, tenantB, tenantPro);
        await dbA.SaveChangesAsync();

        ctxA.SetContext(tenantA.Id);
        var svcA = new EmpresaService(dbA, ctxA, vault, new AuditService(dbA, NullLogger<AuditService>.Instance));

        // 3 empresas permitidas en Trial A
        var (e1, err1) = await svcA.CreateAsync(new CreateEmpresaRequest("20601111111", "EMP UNO SAC", null, "USER1", "PASS1", null, null, null, null));
        var (e2, err2) = await svcA.CreateAsync(new CreateEmpresaRequest("20602222222", "EMP DOS SAC", null, "USER2", "PASS2", null, null, null, null));
        var (e3, err3) = await svcA.CreateAsync(new CreateEmpresaRequest("20603333333", "EMP TRES SAC", null, "USER3", "PASS3", null, null, null, null));
        Assert.NotNull(e1); Assert.Null(err1);
        Assert.NotNull(e2); Assert.Null(err2);
        Assert.NotNull(e3); Assert.Null(err3);

        // 4ta empresa bloqueada por límite MaxEmpresas = 3
        var (e4, err4) = await svcA.CreateAsync(new CreateEmpresaRequest("20604444444", "EMP CUATRO SAC", null, "USER4", "PASS4", null, null, null, null));
        Assert.Null(e4);
        Assert.NotNull(err4);
        Assert.Contains("límite de 3", err4, StringComparison.OrdinalIgnoreCase);

        // Incluso si Tenant A elimina EMP UNO, otro Trial B NO puede abusar del mismo RUC
        await svcA.DeleteAsync(e1!.Id);

        var ctxB = new TenantContext();
        ctxB.SetContext(tenantB.Id);
        await using var dbB = CreateDb(dbName, ctxB);
        var svcB = new EmpresaService(dbB, ctxB, vault, new AuditService(dbB, NullLogger<AuditService>.Instance));

        var (eb, errB) = await svcB.CreateAsync(new CreateEmpresaRequest("20601111111", "EMP UNO SAC", null, "USER1", "PASS1", null, null, null, null));
        Assert.Null(eb);
        Assert.NotNull(errB);
        Assert.Contains("prueba gratuita", errB, StringComparison.OrdinalIgnoreCase);

        // Pero un cliente pago (Active) SÍ puede registrar ese RUC sin restricción
        var ctxPro = new TenantContext();
        ctxPro.SetContext(tenantPro.Id);
        await using var dbPro = CreateDb(dbName, ctxPro);
        var svcPro = new EmpresaService(dbPro, ctxPro, vault, new AuditService(dbPro, NullLogger<AuditService>.Instance));

        var (ePro, errPro) = await svcPro.CreateAsync(new CreateEmpresaRequest("20601111111", "EMP UNO SAC", null, "USER1", "PASS1", null, null, null, null));
        Assert.NotNull(ePro);
        Assert.Null(errPro);
    }

    [Fact]
    public async Task RenewPlan_UpgradesQuotasAndCredits_AndExpiryMarksOverdueAsExpired()
    {
        var dbName = Guid.NewGuid().ToString("N");
        var ctx = new TenantContext();
        await using var db = CreateDb(dbName, ctx);
        var audit = new AuditService(db, NullLogger<AuditService>.Instance);
        var planService = new PlanSuscripcionService(db, ctx, audit);
        await planService.EnsureSeedDataAsync();

        var tenant = new Tenant
        {
            Nombre = "Contadores Norte",
            Slug = "contadores-norte",
            PlanCodigo = "TRIAL",
            Estado = TenantStatus.Trial,
            CreditosDisponibles = 40,
            MaxEmpresas = 3,
            MaxTareasProgramadas = 0,
            SubscriptionEndsAtUtc = DateTime.UtcNow.AddDays(-1) // ya vencido
        };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        // Expiración automática
        var expiredCount = await planService.ExpireOverdueTenantsAsync();
        Assert.Equal(1, expiredCount);

        var reloaded = await db.Tenants.IgnoreQueryFilters().FirstAsync(t => t.Id == tenant.Id);
        Assert.Equal(TenantStatus.Expired, reloaded.Estado);

        // Guard bloquea estudio Expired
        ctx.SetContext(tenant.Id);
        var guard = new TenantFeatureGuard(db, ctx);
        var (allowedExpired, errExpired) = await guard.EnsureModuleEnabledAsync("sire");
        Assert.False(allowedExpired);
        Assert.Contains("vencido", errExpired!, StringComparison.OrdinalIgnoreCase);

        // Renovación a ESTUDIO_PRO por 1 mes (+3000 créditos, 50 empresas, 25 tareas)
        var (pago, errRenew) = await planService.RenovarPlanTenantAsync(
            tenant.Id,
            new RenovarPlanTenantRequest("ESTUDIO_PRO", 1, 129m, "Yape", "OP-998877", "Pago mes 1", true));

        Assert.Null(errRenew);
        Assert.NotNull(pago);
        Assert.Equal(3000, pago.CreditosOtorgados);

        var upgraded = await db.Tenants.IgnoreQueryFilters().FirstAsync(t => t.Id == tenant.Id);
        Assert.Equal(TenantStatus.Active, upgraded.Estado);
        Assert.Equal("ESTUDIO_PRO", upgraded.PlanCodigo);
        Assert.Equal(50, upgraded.MaxEmpresas);
        Assert.Equal(25, upgraded.MaxTareasProgramadas);
        Assert.Equal(3040, upgraded.CreditosDisponibles);
        Assert.True(upgraded.SubscriptionEndsAtUtc > DateTime.UtcNow.AddDays(28));

        // Guard ahora permite operar y respeta FeatureFlags case-insensitive
        var (allowedNow, errNow) = await guard.EnsureModuleEnabledAsync("Spot");
        Assert.True(allowedNow);
        Assert.Null(errNow);
    }
}
