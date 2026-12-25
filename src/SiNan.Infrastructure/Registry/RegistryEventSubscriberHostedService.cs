using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SiNan.Application.Abstractions;
using SiNan.Domain.Registry;
using SiNan.Infrastructure.Caching;
using SiNan.Infrastructure.Messaging;
using SiNan.Shared.Events;
using StackExchange.Redis;

namespace SiNan.Infrastructure.Registry;

/// <summary>
/// Forwards registry events from other nodes to the local instance change
/// notifier, so subscribers on every node learn about registrations, expirations
/// and health changes that happened elsewhere. Events from this node are ignored.
/// </summary>
internal sealed class RegistryEventSubscriberHostedService(
    RedisConnectionProvider connectionProvider,
    IInstanceChangeNotifier notifier,
    IFullResyncSignal resyncSignal,
    INodeIdentity nodeIdentity,
    ILogger<RegistryEventSubscriberHostedService> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var connection = await connectionProvider.GetConnectionAsync();
        var subscriber = connection.GetSubscriber();
        var handler = (RedisChannel _, RedisValue value) => Handle(value);

        await subscriber.SubscribeAsync(RedisChannel.Literal(RedisEventBus.RegistryChannel), handler);
        logger.LogInformation("Subscribed to registry events as node {NodeId}.", nodeIdentity.NodeId);
        resyncSignal.Request();

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Host is shutting down.
        }
        finally
        {
            await subscriber.UnsubscribeAsync(RedisChannel.Literal(RedisEventBus.RegistryChannel), handler);
        }
    }

    private void Handle(RedisValue value)
    {
        try
        {
            var integrationEvent = JsonSerializer.Deserialize<SiNanEvent>(value.ToString(), Json);
            if (integrationEvent is null || !integrationEvent.IsRegistryEvent)
            {
                return;
            }

            if (integrationEvent.Source.EndsWith($"@{nodeIdentity.NodeId}", StringComparison.Ordinal))
            {
                return;
            }

            using var payload = JsonDocument.Parse(integrationEvent.Payload);
            var root = payload.RootElement;

            var change = new InstanceChangeEvent(
                root.GetProperty("serviceId").GetGuid(),
                root.GetProperty("serviceKey").GetString() ?? string.Empty,
                Enum.TryParse<InstanceChangeType>(root.GetProperty("changeType").GetString(), out var changeType)
                    ? changeType
                    : InstanceChangeType.Updated,
                root.TryGetProperty("instanceId", out var instanceId) ? instanceId.GetString() : null,
                integrationEvent.Timestamp);

            notifier.PublishAsync(change).GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to handle a registry event from another node.");
        }
    }
}
