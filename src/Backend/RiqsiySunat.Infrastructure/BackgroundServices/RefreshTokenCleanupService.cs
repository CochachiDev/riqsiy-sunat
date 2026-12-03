using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;

namespace RiqsiySunat.Infrastructure.BackgroundServices;

public class RefreshTokenCleanupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RefreshTokenCleanupService> _logger;

    public RefreshTokenCleanupService(IServiceScopeFactory scopeFactory, ILogger<RefreshTokenCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

                var cutoff = DateTime.UtcNow.AddDays(-30);
                var expiredTokens = await db.RefreshTokens
                    .IgnoreQueryFilters()
                    .Where(rt => (rt.IsRevoked && rt.RevokedAt < cutoff) || rt.ExpiresAt < cutoff)
                    .ToListAsync(stoppingToken);

                if (expiredTokens.Count > 0)
                {
                    db.RefreshTokens.RemoveRange(expiredTokens);
                    await db.SaveChangesAsync(stoppingToken);
                    _logger.LogInformation("RefreshTokenCleanupService eliminó {Count} tokens expirados/revocados.", expiredTokens.Count);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error en RefreshTokenCleanupService.");
            }

            await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
        }
    }
}
