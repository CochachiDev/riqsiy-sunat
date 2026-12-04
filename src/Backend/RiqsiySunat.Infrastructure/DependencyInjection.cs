using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Infrastructure.BackgroundServices;
using RiqsiySunat.Infrastructure.Persistence;
using RiqsiySunat.Infrastructure.Security;
using RiqsiySunat.Infrastructure.Services;
using RiqsiySunat.Infrastructure.Storage;
using RiqsiySunat.Infrastructure.Sunat;
using RiqsiySunat.Infrastructure.Sunat.Internal;
using RiqsiySunat.Infrastructure.Sunat.Official;
using RiqsiySunat.Infrastructure.Tenant;
using StackExchange.Redis;

namespace RiqsiySunat.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration,
        bool enableHangfire = true)
    {
        var connString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");

        services.AddScoped<ITenantContext, TenantContext>();

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connString, npgsql =>
                npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));

        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddSingleton<ISecretVault, AesGcmSecretVault>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<ITenantFeatureGuard, TenantFeatureGuard>();
        services.AddScoped<ICreditLedgerService, CreditLedgerService>();
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddSingleton<ExcelReportService>();
        services.AddSingleton<IExcelReportService>(sp => sp.GetRequiredService<ExcelReportService>());
        services.AddSingleton<RiqsiySunat.Application.Spot.ISpotExcelExporter>(sp => sp.GetRequiredService<ExcelReportService>());
        services.AddSingleton<IUblXmlToPdfConverter, UblXmlToPdfConverter>();
        services.AddHostedService<RefreshTokenCleanupService>();
        services.AddHostedService<SubscriptionExpiryService>();

        // Cliente HTTP para APIs oficiales SUNAT (OAuth2, SIRE, Validación CPE)
        services.AddHttpClient("SunatOfficial", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(45);
            client.DefaultRequestHeaders.Add("User-Agent", "RiqsiySunat-SaaS/1.0");
        });

        // Motor SUNAT: Sticky Proxy ISP + Pool Playwright + Token Broker Redis + APIs Oficiales + APIs Internas
        services.AddSingleton<IStickyProxyResolver, StickyProxyResolver>();
        services.AddSingleton<PlaywrightBrowserPool>();
        services.AddSingleton<ISunatAutomationEngine, PlaywrightSunatEngine>();
        services.AddSingleton<ISunatTokenBroker, RedisTokenBroker>();
        services.AddSingleton<ISunatProgressPublisher, RedisSunatProgressPublisher>();
        services.AddSingleton<ISunatOAuthClient, SunatOAuthClient>();
        services.AddSingleton<ISireApiClient, SireApiClient>();
        services.AddSingleton<IValidacionCpeApiClient, ValidacionCpeApiClient>();
        services.AddSingleton<IApiCpeDownloader, ApiCpeDownloader>();
        services.AddSingleton<IBuzonSolClient, BuzonSolClient>();
        services.AddSingleton<ISpotClient, SpotClient>();
        services.AddSingleton<INotificationSender, NotificationSender>();
        services.AddSingleton<IRucLookupClient, MicrosigRucLookupClient>();

        var redisConn = configuration["Redis:ConnectionString"]
            ?? throw new InvalidOperationException("Redis:ConnectionString is not configured.");

        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var options = ConfigurationOptions.Parse(redisConn);
            options.AbortOnConnectFail = false;
            return ConnectionMultiplexer.Connect(options);
        });

        if (enableHangfire)
        {
            services.AddHangfire(cfg => cfg
                .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings()
                .UsePostgreSqlStorage(c => c.UseNpgsqlConnection(connString)));
            services.AddScoped<IRecurringTaskScheduler, HangfireRecurringTaskScheduler>();
        }

        return services;
    }
}
