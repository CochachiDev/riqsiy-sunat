using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Planes;

namespace RiqsiySunat.Infrastructure.BackgroundServices;

/// <summary>
/// Verifica periódicamente estudios con prueba/suscripción vencida, marca estado Expired
/// y pausa sus tareas programadas recurrentes para evitar consumo innecesario de Playwright.
/// </summary>
public class SubscriptionExpiryService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SubscriptionExpiryService> _logger;

    public SubscriptionExpiryService(IServiceScopeFactory scopeFactory, ILogger<SubscriptionExpiryService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Pequeña espera inicial para no competir con el arranque
        try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var planService = scope.ServiceProvider.GetRequiredService<IPlanSuscripcionService>();
                await planService.EnsureSeedDataAsync(stoppingToken);
                var expiredCount = await planService.ExpireOverdueTenantsAsync(stoppingToken);
                if (expiredCount > 0)
                {
                    _logger.LogInformation("SubscriptionExpiryService marcó {Count} estudio(s) vencido(s) como Expired.", expiredCount);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error en SubscriptionExpiryService.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromHours(6), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
