using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SiNan.Application.Abstractions;
using SiNan.Application.Configuration;
using SiNan.Application.Registry;
using SiNan.Compatibility.Nacos.Grpc;
using SiNan.Shared.Diagnostics;

namespace SiNan.Compatibility.Nacos;

/// <summary>
/// Builds and delivers current-state pushes for Nacos config listeners and
/// service subscriptions. Shared by the event driven push loop and the full
/// resynchronisation triggered when a node joins or rejoins the event channels
/// (risk R6).
/// </summary>
internal sealed class NacosPushDispatcher(
    NacosConnectionRegistry connections,
    IServiceScopeFactory scopeFactory,
    ILogger<NacosPushDispatcher> logger)
{
    public async Task PushConfigAsync(
        NacosConnection connection,
        NacosConfigListener listener,
        CancellationToken cancellationToken)
    {
        try
        {
            using var activity = SiNanActivities.StartProducer("nacos.push.config")
                .Tag("config.data_id", listener.DataId)
                .Tag("config.group", listener.Group)
                .Tag("config.tenant", listener.Tenant);

            var started = Stopwatch.GetTimestamp();

            using var scope = scopeFactory.CreateScope();
            var configuration = scope.ServiceProvider.GetRequiredService<ConfigService>();
            var current = await configuration.GetNacosConfigAsync(
                listener.Tenant,
                listener.Group,
                listener.DataId,
                cancellationToken);

            var payload = NacosPayloadCodec.Create(
                NacosTypes.ConfigChangeNotifyRequest,
                new NacosConfigChangeNotifyRequest
                {
                    DataId = listener.DataId,
                    Group = listener.Group,
                    // Echo the tenant the client registered with, otherwise
                    // the push never matches the client's cache entry.
                    Tenant = listener.RawTenant,
                    ContentPush = current.IsSuccess,
                    Content = current.IsSuccess ? current.Value.Content : null,
                    Md5 = current.IsSuccess ? current.Value.Md5 : null,
                    Type = current.IsSuccess ? current.Value.ContentType : null,
                    LastModified = current.IsSuccess ? current.Value.LastModified : 0
                });

            await DeliverAsync(connection, payload, cancellationToken);
            SiNanMetrics.PushLatencyMilliseconds.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            activity.Outcome(true);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to push a configuration change to a connection.");
        }
    }

    public async Task PushServiceAsync(
        NacosConnection connection,
        NacosServiceSubscription subscription,
        CancellationToken cancellationToken)
    {
        try
        {
            using var activity = SiNanActivities.StartProducer("nacos.push.service")
                .Tag("registry.namespace_id", subscription.Namespace)
                .Tag("registry.group", subscription.Group)
                .Tag("registry.service", subscription.ServiceName);

            var started = Stopwatch.GetTimestamp();

            using var scope = scopeFactory.CreateScope();
            var registry = scope.ServiceProvider.GetRequiredService<RegistryService>();

            var clusters = string.IsNullOrWhiteSpace(subscription.RawClusters)
                ? null
                : subscription.RawClusters.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            var info = await registry.GetServiceInfoAsync(
                subscription.Namespace,
                subscription.Group,
                subscription.ServiceName,
                clusters,
                healthyOnly: false,
                cancellationToken);

            var payload = NacosPayloadCodec.Create(
                NacosTypes.NotifySubscriberRequest,
                new NacosNotifySubscriberRequest
                {
                    Namespace = subscription.RawNamespace,
                    ServiceName = subscription.ServiceName,
                    GroupName = subscription.Group,
                    ServiceInfo = info.IsSuccess
                        ? NacosRequestService.Map(info.Value, subscription.RawClusters)
                        : null
                });

            await DeliverAsync(connection, payload, cancellationToken);
            SiNanMetrics.PushLatencyMilliseconds.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            activity.Outcome(true);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to push an instance change to a connection.");
        }
    }

    /// <summary>
    /// Writes a push to the bi-stream of the connection that registered the listener
    /// or subscription. When that connection carries no stream - unary calls and the
    /// bi-stream can land on different HTTP/2 connections - the push is routed to the
    /// streams of the same authenticated principal instead of being dropped.
    /// </summary>
    private async Task DeliverAsync(NacosConnection owner, Payload payload, CancellationToken cancellationToken)
    {
        if (owner.HasWriter)
        {
            await owner.WriteAsync(payload, cancellationToken);
            return;
        }

        var targets = connections.All
            .Where(candidate => candidate.HasWriter && candidate.UserId == owner.UserId)
            .ToArray();

        if (targets.Length == 0)
        {
            logger.LogWarning(
                "No bi-stream is available to push a change registered on connection {ConnectionId}.",
                owner.ConnectionId);
            return;
        }

        logger.LogDebug(
            "Routing a push registered on connection {ConnectionId} to {Count} stream(s) of the same principal.",
            owner.ConnectionId,
            targets.Length);

        foreach (var target in targets)
        {
            await target.WriteAsync(payload, cancellationToken);
        }
    }
}
