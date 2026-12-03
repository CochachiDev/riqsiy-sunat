using System.Text.Json;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Sunat;
using StackExchange.Redis;

namespace RiqsiySunat.Infrastructure.Sunat;

public class RedisSunatProgressPublisher : ISunatProgressPublisher
{
    public const string ProgressChannel = "riqsiy:sunat:progress";

    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<RedisSunatProgressPublisher> _logger;

    public RedisSunatProgressPublisher(IConnectionMultiplexer redis, ILogger<RedisSunatProgressPublisher> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    public async Task PublishAsync(SunatJobProgressEvent evt, CancellationToken ct = default)
    {
        try
        {
            var sub = _redis.GetSubscriber();
            var payload = JsonSerializer.Serialize(evt);
            await sub.PublishAsync(RedisChannel.Literal(ProgressChannel), payload);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo publicar evento de progreso SignalR en Redis para JobId={JobId}", evt.JobId);
        }
    }
}
