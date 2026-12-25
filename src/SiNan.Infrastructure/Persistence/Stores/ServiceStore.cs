using Microsoft.EntityFrameworkCore;
using SiNan.Application.Abstractions;
using SiNan.Domain.Registry;

namespace SiNan.Infrastructure.Persistence.Stores;

internal sealed class ServiceStore(SiNanDbContext dbContext) : IServiceStore
{
    public Task<ServiceDefinition?> FindServiceAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.Services.FirstOrDefaultAsync(service => service.Id == id, cancellationToken);

    public Task<ServiceDefinition?> FindServiceAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        CancellationToken cancellationToken = default) =>
        dbContext.Services.FirstOrDefaultAsync(
            service => service.NamespaceId == namespaceId
                       && service.GroupName == groupName
                       && service.ServiceName == serviceName,
            cancellationToken);

    public async Task<IReadOnlyList<ServiceDefinition>> ListServicesAsync(
        string? namespaceId,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Services.AsQueryable();

        if (!string.IsNullOrWhiteSpace(namespaceId))
        {
            query = query.Where(service => service.NamespaceId == namespaceId);
        }

        return await query
            .OrderBy(service => service.NamespaceId)
            .ThenBy(service => service.GroupName)
            .ThenBy(service => service.ServiceName)
            .ToListAsync(cancellationToken);
    }

    public async Task AddServiceAsync(ServiceDefinition service, CancellationToken cancellationToken = default) =>
        await dbContext.Services.AddAsync(service, cancellationToken);

    public Task RemoveServiceAsync(ServiceDefinition service, CancellationToken cancellationToken = default)
    {
        dbContext.Services.Remove(service);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<ServiceInstance>> ListPersistentInstancesAsync(
        Guid serviceId,
        CancellationToken cancellationToken = default) =>
        await dbContext.ServiceInstances
            .Where(instance => instance.ServiceId == serviceId)
            .ToListAsync(cancellationToken);

    public async Task<(int Online, int Offline)> CountPersistentInstancesAsync(
        CancellationToken cancellationToken = default)
    {
        var total = await dbContext.ServiceInstances.CountAsync(cancellationToken);

        if (total == 0)
        {
            return (0, 0);
        }

        var online = await dbContext.ServiceInstances
            .CountAsync(instance => instance.Enabled && instance.Healthy, cancellationToken);

        return (online, total - online);
    }

    public Task<ServiceInstance?> FindPersistentInstanceAsync(
        Guid serviceId,
        string ip,
        int port,
        string clusterName,
        CancellationToken cancellationToken = default) =>
        dbContext.ServiceInstances.FirstOrDefaultAsync(
            instance => instance.ServiceId == serviceId
                        && instance.Ip == ip
                        && instance.Port == port
                        && instance.ClusterName == clusterName,
            cancellationToken);

    public async Task AddPersistentInstanceAsync(ServiceInstance instance, CancellationToken cancellationToken = default) =>
        await dbContext.ServiceInstances.AddAsync(instance, cancellationToken);

    public Task RemovePersistentInstanceAsync(ServiceInstance instance, CancellationToken cancellationToken = default)
    {
        dbContext.ServiceInstances.Remove(instance);
        return Task.CompletedTask;
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
