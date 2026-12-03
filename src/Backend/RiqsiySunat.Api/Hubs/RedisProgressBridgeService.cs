using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Infrastructure.Sunat;
using StackExchange.Redis;

namespace RiqsiySunat.Api.Hubs;

/// <summary>
/// Puente Redis Pub/Sub -> SignalR Hub que permite que RiqsiySunat.Worker emita progreso en tiempo real
/// a los clientes WebSocket conectados en RiqsiySunat.Api con aislamiento estricto por TenantId.
/// </summary>
public class RedisProgressBridgeService : BackgroundService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly IHubContext<SunatProgressHub> _hubContext;
    private readonly ILogger<RedisProgressBridgeService> _logger;

    public RedisProgressBridgeService(
        IConnectionMultiplexer redis,
        IHubContext<SunatProgressHub> hubContext,
        ILogger<RedisProgressBridgeService> logger)
    {
        _redis = redis;
        _hubContext = hubContext;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var sub = _redis.GetSubscriber();
        var queue = await sub.SubscribeAsync(RedisChannel.Literal(RedisSunatProgressPublisher.ProgressChannel));

        queue.OnMessage(async msg =>
        {
            try
            {
                if (msg.Message.IsNullOrEmpty) return;
                var evt = JsonSerializer.Deserialize<SunatJobProgressEvent>(msg.Message.ToString());
                if (evt is null) return;

                await _hubContext.Clients
                    .Group(SunatProgressHub.TenantGroup(evt.TenantId))
                    .SendAsync("JobProgress", evt, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error reenviando evento de progreso desde Redis a SignalR.");
            }
        });

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            await queue.UnsubscribeAsync();
        }
    }
}
