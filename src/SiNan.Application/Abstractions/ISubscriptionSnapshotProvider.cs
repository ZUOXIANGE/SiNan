namespace SiNan.Application.Abstractions;

/// <summary>
/// Snapshot of one connection-bound subscriber and the configuration namespaces
/// or services it is currently watching (debts 32/38).
/// </summary>
public sealed record SubscriptionSnapshot(
    string ConnectionId,
    Guid? UserId,
    bool HasPushStream,
    IReadOnlyList<string> ConfigListeners,
    IReadOnlyList<string> ServiceSubscriptions,
    int RegisteredInstances);

public sealed record SubscriptionOverview(
    int Connections,
    int ConfigListenerCount,
    int ServiceSubscriptionCount,
    IReadOnlyList<SubscriptionSnapshot> Items);

/// <summary>
/// Implemented by the protocol adapters that maintain live connections. Kept in
/// the application layer so the management API and the MCP tools can inspect
/// subscriptions without depending on a specific protocol adapter.
/// </summary>
public interface ISubscriptionSnapshotProvider
{
    SubscriptionOverview GetSnapshot();
}
