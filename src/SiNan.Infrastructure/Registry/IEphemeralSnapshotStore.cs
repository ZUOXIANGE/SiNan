namespace SiNan.Infrastructure.Registry;

/// <summary>
/// One durable snapshot row for a live ephemeral instance. The payload is the
/// JSON representation used by the Redis store, so restoring it into Redis or
/// the in-memory fallback preserves all instance fields.
/// </summary>
public sealed record EphemeralSnapshotRecord(
    string ServiceKey,
    string InstanceId,
    string Payload,
    long ExpiresAtUnixMs);

/// <summary>
/// PostgreSQL backed snapshot of ephemeral instance state (risk R5).
/// </summary>
public interface IEphemeralSnapshotStore
{
    Task SaveAsync(IReadOnlyList<EphemeralSnapshotRecord> records, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EphemeralSnapshotRecord>> LoadLiveAsync(long nowUnixMs, CancellationToken cancellationToken = default);
}
