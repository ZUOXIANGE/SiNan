using SiNan.Domain.Registry;

namespace SiNan.Application.Abstractions;

/// <summary>
/// Persistence port for services and persistent instances. Ephemeral instances
/// never reach this store; they live in <see cref="IEphemeralInstanceStore"/>.
/// </summary>
public interface IServiceStore
{
    Task<ServiceDefinition?> FindServiceAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ServiceDefinition?> FindServiceAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ServiceDefinition>> ListServicesAsync(
        string? namespaceId,
        CancellationToken cancellationToken = default);

    Task AddServiceAsync(ServiceDefinition service, CancellationToken cancellationToken = default);

    Task RemoveServiceAsync(ServiceDefinition service, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ServiceInstance>> ListPersistentInstancesAsync(
        Guid serviceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts persistent instances across every service in one query, so that
    /// the overview does not have to read them service by service.
    /// </summary>
    Task<(int Online, int Offline)> CountPersistentInstancesAsync(CancellationToken cancellationToken = default);

    Task<ServiceInstance?> FindPersistentInstanceAsync(
        Guid serviceId,
        string ip,
        int port,
        string clusterName,
        CancellationToken cancellationToken = default);

    Task AddPersistentInstanceAsync(ServiceInstance instance, CancellationToken cancellationToken = default);

    Task RemovePersistentInstanceAsync(ServiceInstance instance, CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
