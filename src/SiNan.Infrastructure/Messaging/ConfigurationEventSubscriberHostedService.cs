using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SiNan.Application.Abstractions;
using SiNan.Infrastructure.Caching;
using SiNan.Shared.Events;
using StackExchange.Redis;

namespace SiNan.Infrastructure.Messaging;

/// <summary>
/// Receives configuration events from other nodes and forwards them to the local
/// change notifier, so that long polling and push connections on every node see a
/// publish that happened elsewhere. Events published by this node are ignored to
/// avoid duplicate notifications.
/// </summary>
internal sealed class ConfigurationEventSubscriberHostedService(
    RedisConnectionProvider connectionProvider,
    IConfigChangeNotifier notifier,
    IConfigCache cache,
    IFullResyncSignal resyncSignal,
    INodeIdentity nodeIdentity,
    ILogger<ConfigurationEventSubscriberHostedService> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var connection = await connectionProvider.GetConnectionAsync();
        var subscriber = connection.GetSubscriber();

        var handler = (RedisChannel _, RedisValue value) => HandleAsync(value);
        await subscriber.SubscribeAsync(RedisChannel.Literal(RedisEventBus.ConfigurationChannel), handler);

        logger.LogInformation("Subscribed to configuration events as node {NodeId}.", nodeIdentity.NodeId);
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
            await subscriber.UnsubscribeAsync(RedisChannel.Literal(RedisEventBus.ConfigurationChannel), handler);
        }
    }

    private void HandleAsync(RedisValue value)
    {
        try
        {
            var integrationEvent = JsonSerializer.Deserialize<SiNanEvent>(value.ToString(), Json);
            if (integrationEvent is null || !integrationEvent.IsConfigurationEvent)
            {
                return;
            }

            if (integrationEvent.Source.EndsWith($"@{nodeIdentity.NodeId}", StringComparison.Ordinal))
            {
                return;
            }

            using var payload = JsonDocument.Parse(integrationEvent.Payload);
            var root = payload.RootElement;

            var scopeId = root.GetProperty("scopeId").GetGuid();
            var version = root.GetProperty("version").GetInt64();
            var releaseId = root.GetProperty("releaseId").GetGuid();

            // Apollo watchers subscribe to the environment prefixed internal
            // keys, while the payload also carries the protocol key. Every key
            // must be notified, otherwise a change published on another node
            // never reaches the long polling clients of this node.
            var keys = new List<string>();

            if (root.TryGetProperty("notificationKeys", out var keyList)
                && keyList.ValueKind == JsonValueKind.Array)
            {
                keys.AddRange(keyList.EnumerateArray().Select(item => item.GetString() ?? string.Empty));
            }

            if (root.TryGetProperty("notificationKey", out var singleKey)
                && singleKey.GetString() is { Length: > 0 } primary)
            {
                keys.Add(primary);
            }

            cache.Invalidate(scopeId);

            foreach (var key in keys.Where(key => key.Length > 0).Distinct(StringComparer.Ordinal))
            {
                notifier.PublishAsync(
                    new ConfigChangeNotification(scopeId, key, version, releaseId, integrationEvent.Timestamp))
                    .GetAwaiter()
                    .GetResult();
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to handle a configuration event from another node.");
        }
    }
}
