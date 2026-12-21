using Microsoft.Extensions.Logging;
using SiNan.Application.Abstractions;
using SiNan.Shared.Events;
using StackExchange.Redis;

namespace SiNan.Infrastructure.Messaging;

/// <summary>
/// Publishes integration events to Redis pub/sub so that other nodes can react.
/// Configuration and registry events use separate channels (ADR-0003).
/// </summary>
internal sealed class RedisEventBus(
    IConnectionMultiplexer connection,
    ILogger<RedisEventBus> logger) : IEventBus
{
    public const string ConfigurationChannel = "sinan.events.configuration";

    public const string RegistryChannel = "sinan.events.registry";

    public async Task PublishAsync(SiNanEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        var channel = integrationEvent.IsRegistryEvent ? RegistryChannel : ConfigurationChannel;
        var payload = System.Text.Json.JsonSerializer.Serialize(integrationEvent);

        await connection.GetSubscriber().PublishAsync(RedisChannel.Literal(channel), payload);

        logger.LogDebug(
            "Published event {EventType} for {ResourceId} to {Channel}.",
            integrationEvent.EventType,
            integrationEvent.ResourceId,
            channel);
    }
}
