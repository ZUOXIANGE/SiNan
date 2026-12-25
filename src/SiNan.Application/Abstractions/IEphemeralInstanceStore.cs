using SiNan.Domain.Registry;

namespace SiNan.Application.Abstractions;

public sealed record EphemeralInstanceState(
    Guid ServiceId,
    string ServiceKey,
    string InstanceId,
    ServiceInstance Instance,
    DateTimeOffset ExpiresAt);

public sealed record ExpiredEphemeralInstance(
    Guid ServiceId,
    string ServiceKey,
    string InstanceId,
    ServiceInstance Instance);

/// <summary>
/// High frequency state store for ephemeral instances. Heartbeats only refresh an
/// expiry timestamp here; they never write to the database. The production
/// implementation is Redis backed; an in-memory implementation exists for
/// development and hermetic tests.
/// </summary>
public interface IEphemeralInstanceStore
{
    Task UpsertAsync(
        ServiceDefinition service,
        ServiceInstance instance,
        string instanceId,
        TimeSpan timeToLive,
        CancellationToken cancellationToken = default);

    Task<EphemeralInstanceState?> RenewAsync(
        ServiceDefinition service,
        string instanceId,
        TimeSpan timeToLive,
        CancellationToken cancellationToken = default);

    Task<EphemeralInstanceState?> FindAsync(
        ServiceDefinition service,
        string instanceId,
        CancellationToken cancellationToken = default);

    Task<EphemeralInstanceState?> FindAsync(
        ServiceDefinition service,
        string ip,
        int port,
        string clusterName,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EphemeralInstanceState>> ListAsync(
        ServiceDefinition service,
        CancellationToken cancellationToken = default);

    Task<ExpiredEphemeralInstance?> RemoveAsync(
        string serviceKey,
        string instanceId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExpiredEphemeralInstance>> ListExpiredAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts live ephemeral instances across every service, so that the overview
    /// does not have to read them service by service.
    /// </summary>
    Task<(int Online, int Offline)> CountAsync(CancellationToken cancellationToken = default);
}
