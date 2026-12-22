using System.Text.Json;
using SiNan.Application.Abstractions;
using SiNan.Domain.Primitives;
using SiNan.Domain.Registry;
using SiNan.Shared.Diagnostics;
using SiNan.Shared.Events;
using SiNan.Shared.Results;

namespace SiNan.Application.Registry;

public sealed record RegisterInstanceRequest(
    string NamespaceId,
    string GroupName,
    string ServiceName,
    string Ip,
    int Port,
    double Weight,
    bool Enabled,
    bool Ephemeral,
    string ClusterName,
    IReadOnlyDictionary<string, string> Metadata);

public sealed record InstanceSummary(
    Guid Id,
    string InstanceId,
    string Ip,
    int Port,
    double Weight,
    bool Healthy,
    bool Enabled,
    bool Ephemeral,
    string ClusterName,
    IReadOnlyDictionary<string, string> Metadata);

public sealed record ServiceSummary(
    Guid Id,
    string NamespaceId,
    string GroupName,
    string ServiceName,
    bool IsEphemeral,
    double ProtectionThreshold,
    string ServiceKey,
    DateTimeOffset CreatedAt);

public sealed record ServiceInfoView(
    string NamespaceId,
    string GroupName,
    string ServiceName,
    string ServiceKey,
    IReadOnlyList<InstanceSummary> Instances,
    bool ProtectionTriggered);

public sealed record InstanceCounts(int Online, int Offline);

/// <summary>
/// Registry use cases. Ephemeral instances are kept in the high frequency state
/// store (heartbeats never touch the database); persistent instances live in the
/// database and are health checked actively. Every change publishes an event and
/// notifies subscribers.
/// </summary>
public sealed class RegistryService(
    IServiceStore services,
    IEphemeralInstanceStore ephemeralInstances,
    IInstanceChangePublisher changePublisher,
    RegistryOptions options,
    TimeProvider timeProvider)
{
    public async Task<Result<ServiceSummary>> CreateServiceAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        bool isEphemeral,
        CancellationToken cancellationToken = default)
    {
        if (await services.FindServiceAsync(namespaceId, groupName, serviceName, cancellationToken) is not null)
        {
            return Result<ServiceSummary>.Failure(Error.Conflict("service.exists", "The service already exists."));
        }

        var service = new ServiceDefinition(
            Guid.NewGuid(),
            namespaceId,
            groupName,
            serviceName,
            isEphemeral,
            timeProvider.GetUtcNow());

        await services.AddServiceAsync(service, cancellationToken);
        await services.SaveChangesAsync(cancellationToken);

        return Result<ServiceSummary>.Success(ToSummary(service));
    }

    public async Task<IReadOnlyList<ServiceSummary>> ListServicesAsync(
        string? namespaceId,
        CancellationToken cancellationToken = default)
    {
        var all = await services.ListServicesAsync(namespaceId, cancellationToken);
        return all.Select(ToSummary).ToArray();
    }

    public async Task<Result<ServiceSummary>> GetServiceAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var service = await services.FindServiceAsync(id, cancellationToken);
        return service is null
            ? Result<ServiceSummary>.Failure(Error.NotFound("service.not_found", "The service does not exist."))
            : Result<ServiceSummary>.Success(ToSummary(service));
    }

    public async Task<Result> DeleteServiceAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var service = await services.FindServiceAsync(id, cancellationToken);
        if (service is null)
        {
            return Result.Failure(Error.NotFound("service.not_found", "The service does not exist."));
        }

        foreach (var instance in await ephemeralInstances.ListAsync(service, cancellationToken))
        {
            await ephemeralInstances.RemoveAsync(service.ServiceKey, instance.InstanceId, cancellationToken);
        }

        await services.RemoveServiceAsync(service, cancellationToken);
        await services.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public Task<Result<InstanceSummary>> RegisterInstanceAsync(
        RegisterInstanceRequest request,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "registry.instance.register",
            async () =>
            {
                var result = await RegisterInstanceCoreAsync(request, cancellationToken);

                if (result.IsSuccess)
                {
                    SiNanMetrics.InstanceChangeCount.Add(1);
                }

                return result;
            },
            ("registry.namespace_id", request.NamespaceId),
            ("registry.group", request.GroupName),
            ("registry.service", request.ServiceName),
            ("registry.instance", $"{request.Ip}:{request.Port}"),
            ("registry.ephemeral", request.Ephemeral));

    private async Task<Result<InstanceSummary>> RegisterInstanceCoreAsync(
        RegisterInstanceRequest request,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var service = await services.FindServiceAsync(
            request.NamespaceId,
            request.GroupName,
            request.ServiceName,
            cancellationToken);

        if (service is null)
        {
            service = new ServiceDefinition(
                Guid.NewGuid(),
                request.NamespaceId,
                request.GroupName,
                request.ServiceName,
                request.Ephemeral,
                now);

            await services.AddServiceAsync(service, cancellationToken);
            await services.SaveChangesAsync(cancellationToken);
        }
        else
        {
            try
            {
                service.EnsureInstanceKindAllowed(request.Ephemeral);
            }
            catch (DomainException exception)
            {
                return Result<InstanceSummary>.Failure(Error.Conflict(exception.Code, exception.Message));
            }
        }

        var cluster = string.IsNullOrWhiteSpace(request.ClusterName)
            ? ServiceDefinition.DefaultCluster
            : request.ClusterName.Trim();

        var instanceId = BuildInstanceId(service, request.Ip, request.Port, cluster);
        var changeType = InstanceChangeType.Registered;
        ServiceInstance instance;

        if (request.Ephemeral)
        {
            var existing = await ephemeralInstances.FindAsync(service, instanceId, cancellationToken);

            if (existing is null)
            {
                instance = new ServiceInstance(
                    Guid.NewGuid(),
                    service.Id,
                    request.Ip,
                    request.Port,
                    request.Weight,
                    healthy: true,
                    request.Enabled,
                    ephemeral: true,
                    cluster,
                    request.Metadata,
                    now);
            }
            else
            {
                instance = existing.Instance;
                instance.Update(request.Weight, request.Enabled, cluster, request.Metadata, now);
                changeType = InstanceChangeType.Updated;
            }

            await ephemeralInstances.UpsertAsync(
                service,
                instance,
                instanceId,
                TimeSpan.FromSeconds(Math.Max(options.EphemeralInstanceTtlSeconds, 1)),
                cancellationToken);
        }
        else
        {
            var existing = await services.FindPersistentInstanceAsync(
                service.Id,
                request.Ip,
                request.Port,
                cluster,
                cancellationToken);

            if (existing is null)
            {
                // Persistent instances start unhealthy until the active health check passes.
                instance = new ServiceInstance(
                    Guid.NewGuid(),
                    service.Id,
                    request.Ip,
                    request.Port,
                    request.Weight,
                    healthy: false,
                    request.Enabled,
                    ephemeral: false,
                    cluster,
                    request.Metadata,
                    now);

                await services.AddPersistentInstanceAsync(instance, cancellationToken);
            }
            else
            {
                instance = existing;
                instance.Update(request.Weight, request.Enabled, cluster, request.Metadata, now);
                changeType = InstanceChangeType.Updated;
            }

            await services.SaveChangesAsync(cancellationToken);
        }

        await changePublisher.PublishAsync(service.Id, service.ServiceKey, changeType, instanceId, cancellationToken);
        return Result<InstanceSummary>.Success(ToSummary(instance, instanceId));
    }

    public Task<Result> DeregisterInstanceAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        string ip,
        int port,
        string clusterName,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "registry.instance.deregister",
            async () =>
            {
                var result = await DeregisterInstanceCoreAsync(namespaceId, groupName, serviceName, ip, port, clusterName, cancellationToken);

                if (result.IsSuccess)
                {
                    SiNanMetrics.InstanceChangeCount.Add(1);
                }

                return result;
            },
            ("registry.namespace_id", namespaceId),
            ("registry.group", groupName),
            ("registry.service", serviceName),
            ("registry.instance", $"{ip}:{port}"));

    private async Task<Result> DeregisterInstanceCoreAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        string ip,
        int port,
        string clusterName,
        CancellationToken cancellationToken = default)
    {
        var service = await services.FindServiceAsync(namespaceId, groupName, serviceName, cancellationToken);
        if (service is null)
        {
            return Result.Failure(Error.NotFound("service.not_found", "The service does not exist."));
        }

        var cluster = string.IsNullOrWhiteSpace(clusterName) ? ServiceDefinition.DefaultCluster : clusterName.Trim();
        var instanceId = BuildInstanceId(service, ip, port, cluster);

        if (service.IsEphemeral)
        {
            var removed = await ephemeralInstances.RemoveAsync(service.ServiceKey, instanceId, cancellationToken);
            if (removed is null)
            {
                return Result.Failure(Error.NotFound("instance.not_found", "The instance does not exist."));
            }
        }
        else
        {
            var instance = await services.FindPersistentInstanceAsync(service.Id, ip, port, cluster, cancellationToken);
            if (instance is null)
            {
                return Result.Failure(Error.NotFound("instance.not_found", "The instance does not exist."));
            }

            await services.RemovePersistentInstanceAsync(instance, cancellationToken);
            await services.SaveChangesAsync(cancellationToken);
        }

        await changePublisher.PublishAsync(
            service.Id,
            service.ServiceKey,
            InstanceChangeType.Deregistered,
            instanceId,
            cancellationToken);
        return Result.Success();
    }

    public Task<Result<bool>> HeartbeatAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        string ip,
        int port,
        string clusterName,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "registry.instance.heartbeat",
            async () =>
            {
                SiNanMetrics.InstanceHeartbeatCount.Add(1);
                return await HeartbeatCoreAsync(namespaceId, groupName, serviceName, ip, port, clusterName, cancellationToken);
            },
            ("registry.namespace_id", namespaceId),
            ("registry.group", groupName),
            ("registry.service", serviceName),
            ("registry.instance", $"{ip}:{port}"));

    private async Task<Result<bool>> HeartbeatCoreAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        string ip,
        int port,
        string clusterName,
        CancellationToken cancellationToken = default)
    {
        var service = await services.FindServiceAsync(namespaceId, groupName, serviceName, cancellationToken);
        if (service is null)
        {
            return Result<bool>.Failure(Error.NotFound("service.not_found", "The service does not exist."));
        }

        var cluster = string.IsNullOrWhiteSpace(clusterName) ? ServiceDefinition.DefaultCluster : clusterName.Trim();
        var instanceId = BuildInstanceId(service, ip, port, cluster);

        if (service.IsEphemeral)
        {
            var renewed = await ephemeralInstances.RenewAsync(
                service,
                instanceId,
                TimeSpan.FromSeconds(Math.Max(options.EphemeralInstanceTtlSeconds, 1)),
                cancellationToken);

            return renewed is null
                ? Result<bool>.Failure(Error.NotFound("instance.not_found", "instance not found, please register again"))
                : Result<bool>.Success(true);
        }

        // Persistent instances are health checked actively; a heartbeat only confirms existence.
        var persistent = await services.FindPersistentInstanceAsync(service.Id, ip, port, cluster, cancellationToken);
        return persistent is null
            ? Result<bool>.Failure(Error.NotFound("instance.not_found", "instance not found, please register again"))
            : Result<bool>.Success(true);
    }

    public async Task<Result<InstanceSummary>> UpdateInstanceAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        string ip,
        int port,
        string clusterName,
        double weight,
        bool enabled,
        IReadOnlyDictionary<string, string> metadata,
        CancellationToken cancellationToken = default)
    {
        var service = await services.FindServiceAsync(namespaceId, groupName, serviceName, cancellationToken);
        if (service is null)
        {
            return Result<InstanceSummary>.Failure(Error.NotFound("service.not_found", "The service does not exist."));
        }

        var cluster = string.IsNullOrWhiteSpace(clusterName) ? ServiceDefinition.DefaultCluster : clusterName.Trim();
        var instanceId = BuildInstanceId(service, ip, port, cluster);
        var now = timeProvider.GetUtcNow();
        ServiceInstance instance;

        if (service.IsEphemeral)
        {
            var state = await ephemeralInstances.FindAsync(service, instanceId, cancellationToken);
            if (state is null)
            {
                return Result<InstanceSummary>.Failure(Error.NotFound("instance.not_found", "The instance does not exist."));
            }

            instance = state.Instance;
            instance.Update(weight, enabled, cluster, metadata, now);

            await ephemeralInstances.UpsertAsync(
                service,
                instance,
                instanceId,
                TimeSpan.FromSeconds(Math.Max(options.EphemeralInstanceTtlSeconds, 1)),
                cancellationToken);
        }
        else
        {
            var persistent = await services.FindPersistentInstanceAsync(service.Id, ip, port, cluster, cancellationToken);
            if (persistent is null)
            {
                return Result<InstanceSummary>.Failure(Error.NotFound("instance.not_found", "The instance does not exist."));
            }

            instance = persistent;
            instance.Update(weight, enabled, cluster, metadata, now);
            await services.SaveChangesAsync(cancellationToken);
        }

        await changePublisher.PublishAsync(
            service.Id,
            service.ServiceKey,
            InstanceChangeType.Updated,
            instanceId,
            cancellationToken);
        return Result<InstanceSummary>.Success(ToSummary(instance, instanceId));
    }

    public Task<Result<IReadOnlyList<InstanceSummary>>> ListInstancesAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "registry.instance.list",
            () => ListInstancesCoreAsync(namespaceId, groupName, serviceName, cancellationToken),
            ("registry.namespace_id", namespaceId),
            ("registry.group", groupName),
            ("registry.service", serviceName));

    private async Task<Result<IReadOnlyList<InstanceSummary>>> ListInstancesCoreAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        CancellationToken cancellationToken = default)
    {
        var service = await services.FindServiceAsync(namespaceId, groupName, serviceName, cancellationToken);
        if (service is null)
        {
            return Result<IReadOnlyList<InstanceSummary>>.Failure(
                Error.NotFound("service.not_found", "The service does not exist."));
        }

        var instances = await CollectInstancesAsync(service, cancellationToken);
        return Result<IReadOnlyList<InstanceSummary>>.Success(instances);
    }

    /// <summary>
    /// Instance totals across every service for the portal overview. An instance
    /// counts as online when it is both enabled and healthy. The services are read
    /// sequentially because the stores are scoped and not safe for concurrent use.
    /// </summary>
    public async Task<InstanceCounts> CountInstancesAsync(CancellationToken cancellationToken = default)
    {
        var all = await services.ListServicesAsync(null, cancellationToken);
        var online = 0;
        var offline = 0;

        foreach (var service in all)
        {
            foreach (var instance in await CollectInstancesAsync(service, cancellationToken))
            {
                if (instance.Enabled && instance.Healthy)
                {
                    online++;
                }
                else
                {
                    offline++;
                }
            }
        }

        return new InstanceCounts(online, offline);
    }

    public Task<Result<ServiceInfoView>> GetServiceInfoAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        IReadOnlyCollection<string>? clusters,
        bool healthyOnly,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "registry.discovery",
            () => GetServiceInfoCoreAsync(namespaceId, groupName, serviceName, clusters, healthyOnly, cancellationToken),
            ("registry.namespace_id", namespaceId),
            ("registry.group", groupName),
            ("registry.service", serviceName),
            ("registry.healthy_only", healthyOnly));

    private async Task<Result<ServiceInfoView>> GetServiceInfoCoreAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        IReadOnlyCollection<string>? clusters,
        bool healthyOnly,
        CancellationToken cancellationToken = default)
    {
        var service = await services.FindServiceAsync(namespaceId, groupName, serviceName, cancellationToken);
        if (service is null)
        {
            return Result<ServiceInfoView>.Failure(Error.NotFound("service.not_found", "The service does not exist."));
        }

        var instances = await CollectInstancesAsync(service, cancellationToken);

        // Discovery never returns disabled instances.
        var enabled = instances.Where(instance => instance.Enabled).ToArray();

        if (clusters is { Count: > 0 })
        {
            enabled = enabled
                .Where(instance => clusters.Contains(instance.ClusterName, StringComparer.Ordinal))
                .ToArray();
        }

        var protectionTriggered = false;
        var selected = healthyOnly ? enabled.Where(instance => instance.Healthy).ToArray() : enabled;

        if (service.ProtectionThreshold > 0 && enabled.Length > 0)
        {
            var healthyRatio = (double)enabled.Count(instance => instance.Healthy) / enabled.Length;

            if (healthyRatio < service.ProtectionThreshold)
            {
                // Health protection: return every enabled instance instead of an
                // empty or nearly empty list.
                selected = enabled;
                protectionTriggered = true;
            }
        }

        return Result<ServiceInfoView>.Success(new ServiceInfoView(
            service.NamespaceId,
            service.GroupName,
            service.ServiceName,
            service.ServiceKey,
            selected,
            protectionTriggered));
    }

    private async Task<IReadOnlyList<InstanceSummary>> CollectInstancesAsync(
        ServiceDefinition service,
        CancellationToken cancellationToken)
    {
        var summaries = new List<InstanceSummary>();

        foreach (var state in await ephemeralInstances.ListAsync(service, cancellationToken))
        {
            summaries.Add(ToSummary(state.Instance, state.InstanceId));
        }

        foreach (var instance in await services.ListPersistentInstancesAsync(service.Id, cancellationToken))
        {
            summaries.Add(ToSummary(instance, instance.BuildInstanceId(service)));
        }

        return summaries
            .OrderBy(instance => instance.ClusterName, StringComparer.Ordinal)
            .ThenBy(instance => instance.Ip, StringComparer.Ordinal)
            .ThenBy(instance => instance.Port)
            .ToArray();
    }

    private static string BuildInstanceId(ServiceDefinition service, string ip, int port, string cluster) =>
        $"{ip.Trim()}#{port}#{cluster}#{service.GroupedName}";

    private static ServiceSummary ToSummary(ServiceDefinition service) => new(
        service.Id,
        service.NamespaceId,
        service.GroupName,
        service.ServiceName,
        service.IsEphemeral,
        service.ProtectionThreshold,
        service.ServiceKey,
        service.CreatedAt);

    private static InstanceSummary ToSummary(ServiceInstance instance, string instanceId) => new(
        instance.Id,
        instanceId,
        instance.Ip,
        instance.Port,
        instance.Weight,
        instance.Healthy,
        instance.Enabled,
        instance.Ephemeral,
        instance.ClusterName,
        instance.Metadata);
}
