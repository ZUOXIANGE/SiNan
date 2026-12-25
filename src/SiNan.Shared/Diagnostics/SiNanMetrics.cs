using System.Diagnostics.Metrics;

namespace SiNan.Shared.Diagnostics;

/// <summary>
/// Platform metrics. Only low cardinality dimensions are allowed; per resource
/// identifiers belong in logs and traces, never in metric labels (risk R12).
/// </summary>
public static class SiNanMetrics
{
    public const string MeterName = "SiNan.Platform";

    public static readonly Meter Meter = new(MeterName, "1.0.0");

    public static readonly Counter<long> ConfigFetchCount =
        Meter.CreateCounter<long>("sinan.config.fetch.count", description: "Configuration fetch requests.");

    public static readonly Counter<long> ConfigPublishCount =
        Meter.CreateCounter<long>("sinan.config.publish.count", description: "Configuration publish operations.");

    public static readonly Counter<long> ConfigChangeNotificationCount =
        Meter.CreateCounter<long>("sinan.config.notification.count", description: "Configuration change notifications.");

    public static readonly UpDownCounter<long> LongPollingActiveCount =
        Meter.CreateUpDownCounter<long>("sinan.config.long_polling.active", description: "Active long polling requests.");

    public static readonly Counter<long> InstanceHeartbeatCount =
        Meter.CreateCounter<long>("sinan.registry.heartbeat.count", description: "Instance heartbeats.");

    public static readonly Counter<long> InstanceChangeCount =
        Meter.CreateCounter<long>("sinan.registry.instance_change.count", description: "Instance change events.");

    public static readonly UpDownCounter<long> SubscriptionActiveCount =
        Meter.CreateUpDownCounter<long>("sinan.registry.subscription.active", description: "Active service subscriptions.");

    public static readonly Histogram<double> PushLatencyMilliseconds =
        Meter.CreateHistogram<double>("sinan.push.latency.ms", unit: "ms", description: "Push latency.");

    public static readonly Counter<long> PushDroppedCount =
        Meter.CreateCounter<long>("sinan.push.dropped.count", description: "Pushes dropped by connection backpressure.");

    public static readonly Counter<long> ConnectionLimitRejectedCount =
        Meter.CreateCounter<long>("sinan.connection.rejected.count", description: "Connections or subscriptions rejected by a configured quota.");

    public static readonly Counter<long> FullResyncCount =
        Meter.CreateCounter<long>("sinan.resync.count", description: "Full state resynchronisations after a channel reconnect.");

    public static readonly Counter<long> EphemeralFallbackCount =
        Meter.CreateCounter<long>("sinan.registry.ephemeral_fallback.count", description: "Ephemeral instance operations served from the durable snapshot fallback.");
}
