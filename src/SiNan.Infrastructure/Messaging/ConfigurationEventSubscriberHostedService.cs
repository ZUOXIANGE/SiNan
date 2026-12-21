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
            var notificationKey = root.GetProperty("notificationKey").GetString() ?? string.Empty;
            var version = root.GetProperty("version").GetInt64();
            var releaseId = root.GetProperty("releaseId").GetGuid();

            cache.Invalidate(scopeId);

            notifier.PublishAsync(
                new ConfigChangeNotification(scopeId, notificationKey, version, releaseId, integrationEvent.Timestamp))
                .GetAwaiter()
                .GetResult();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to handle a configuration event from another node.");
        }
    }
}
