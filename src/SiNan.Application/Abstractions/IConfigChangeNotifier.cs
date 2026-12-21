namespace SiNan.Application.Abstractions;

public sealed record ConfigChangeNotification(
    Guid ScopeId,
    string NotificationKey,
    long Version,
    Guid ReleaseId,
    DateTimeOffset OccurredAt);

/// <summary>
/// In-process fan out of configuration changes. Protocol adapters subscribe by
/// watch key (long polling for Apollo, gRPC push for Nacos). Cross node
/// propagation happens through the configuration event channel.
/// </summary>
public interface IConfigChangeNotifier
{
    Task PublishAsync(ConfigChangeNotification notification, CancellationToken cancellationToken = default);

    IAsyncEnumerable<ConfigChangeNotification> SubscribeAsync(
        IReadOnlyCollection<string> watchKeys,
        CancellationToken cancellationToken);

    /// <summary>Subscribes to every configuration change; used by server side pushers.</summary>
    IAsyncEnumerable<ConfigChangeNotification> SubscribeAllAsync(CancellationToken cancellationToken);
}
