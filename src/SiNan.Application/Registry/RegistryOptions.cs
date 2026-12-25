namespace SiNan.Application.Registry;

/// <summary>
/// Registry tuning. Ephemeral instances expire without heartbeat; persistent
/// instances are health checked actively.
/// </summary>
public sealed class RegistryOptions
{
    public const string SectionName = "Registry";

    public int EphemeralInstanceTtlSeconds { get; set; } = 15;

    public int ExpiryScanIntervalSeconds { get; set; } = 1;

    public int ExpiryScanBatchSize { get; set; } = 200;

    public int HealthCheckIntervalSeconds { get; set; } = 5;

    public int HealthCheckTimeoutMilliseconds { get; set; } = 1000;

    /// <summary>
    /// Interval for persisting live ephemeral instance snapshots to PostgreSQL
    /// so that a Redis failure does not lose service discovery state (risk R5).
    /// </summary>
    public int SnapshotIntervalSeconds { get; set; } = 15;
}
