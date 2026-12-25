using System.Collections.Concurrent;
using SiNan.Application.Abstractions;
using SiNan.Domain.Registry;

namespace SiNan.Infrastructure.Registry;

/// <summary>
/// In-memory ephemeral instance store for development and hermetic tests. It has
/// the same semantics as the Redis store (TTL based expiry, heartbeat renewals)
/// but is single node; production must use <see cref="RedisEphemeralInstanceStore"/>.
/// </summary>
public sealed class InMemoryEphemeralInstanceStore(TimeProvider timeProvider) : IEphemeralInstanceStore
{
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, EphemeralInstanceState>> _services =
        new(StringComparer.Ordinal);

    public Task UpsertAsync(
        ServiceDefinition service,
        ServiceInstance instance,
        string instanceId,
        TimeSpan timeToLive,
        CancellationToken cancellationToken = default)
    {
        var state = new EphemeralInstanceState(
            service.Id,
            service.ServiceKey,
            instanceId,
            instance,
            timeProvider.GetUtcNow() + timeToLive);

        _services.GetOrAdd(service.ServiceKey, _ => new ConcurrentDictionary<string, EphemeralInstanceState>(StringComparer.Ordinal))[instanceId] = state;
        return Task.CompletedTask;
    }

    public Task<EphemeralInstanceState?> RenewAsync(
        ServiceDefinition service,
        string instanceId,
        TimeSpan timeToLive,
        CancellationToken cancellationToken = default)
    {
        if (!_services.TryGetValue(service.ServiceKey, out var instances)
            || !instances.TryGetValue(instanceId, out var state)
            || state.ExpiresAt <= timeProvider.GetUtcNow())
        {
            return Task.FromResult<EphemeralInstanceState?>(null);
        }

        var renewed = state with { ExpiresAt = timeProvider.GetUtcNow() + timeToLive };
        instances[instanceId] = renewed;
        return Task.FromResult<EphemeralInstanceState?>(renewed);
    }

    public Task<EphemeralInstanceState?> FindAsync(
        ServiceDefinition service,
        string instanceId,
        CancellationToken cancellationToken = default)
    {
        if (!_services.TryGetValue(service.ServiceKey, out var instances)
            || !instances.TryGetValue(instanceId, out var state)
            || state.ExpiresAt <= timeProvider.GetUtcNow())
        {
            return Task.FromResult<EphemeralInstanceState?>(null);
        }

        return Task.FromResult<EphemeralInstanceState?>(state);
    }

    public Task<EphemeralInstanceState?> FindAsync(
        ServiceDefinition service,
        string ip,
        int port,
        string clusterName,
        CancellationToken cancellationToken = default)
    {
        if (!_services.TryGetValue(service.ServiceKey, out var instances))
        {
            return Task.FromResult<EphemeralInstanceState?>(null);
        }

        var now = timeProvider.GetUtcNow();
        var match = instances.Values.FirstOrDefault(state =>
            state.ExpiresAt > now
            && state.Instance.Ip == ip
            && state.Instance.Port == port
            && state.Instance.ClusterName == clusterName);

        return Task.FromResult(match);
    }

    public Task<IReadOnlyList<EphemeralInstanceState>> ListAsync(
        ServiceDefinition service,
        CancellationToken cancellationToken = default)
    {
        if (!_services.TryGetValue(service.ServiceKey, out var instances))
        {
            return Task.FromResult<IReadOnlyList<EphemeralInstanceState>>([]);
        }

        var now = timeProvider.GetUtcNow();
        IReadOnlyList<EphemeralInstanceState> states = instances.Values
            .Where(state => state.ExpiresAt > now)
            .ToArray();

        return Task.FromResult(states);
    }

    public Task<ExpiredEphemeralInstance?> RemoveAsync(
        string serviceKey,
        string instanceId,
        CancellationToken cancellationToken = default)
    {
        if (!_services.TryGetValue(serviceKey, out var instances)
            || !instances.TryRemove(instanceId, out var state))
        {
            return Task.FromResult<ExpiredEphemeralInstance?>(null);
        }

        return Task.FromResult<ExpiredEphemeralInstance?>(
            new ExpiredEphemeralInstance(state.ServiceId, state.ServiceKey, state.InstanceId, state.Instance));
    }

    public Task<IReadOnlyList<ExpiredEphemeralInstance>> ListExpiredAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        var expired = new List<ExpiredEphemeralInstance>();

        foreach (var instances in _services.Values)
        {
            foreach (var state in instances.Values)
            {
                if (state.ExpiresAt <= now)
                {
                    expired.Add(new ExpiredEphemeralInstance(
                        state.ServiceId,
                        state.ServiceKey,
                        state.InstanceId,
                        state.Instance));

                    if (expired.Count >= batchSize)
                    {
                        return Task.FromResult<IReadOnlyList<ExpiredEphemeralInstance>>(expired);
                    }
                }
            }
        }

        return Task.FromResult<IReadOnlyList<ExpiredEphemeralInstance>>(expired);
    }

    /// <summary>Seeds the degraded fallback from durable PostgreSQL snapshots.</summary>
    public Task RestoreAsync(IReadOnlyList<EphemeralSnapshotRecord> records, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        foreach (var record in records)
        {
            var state = RedisEphemeralInstanceStore.FromPayload(record.Payload);
            if (state is null || state.ExpiresAt <= now)
            {
                continue;
            }

            _services.GetOrAdd(state.ServiceKey, _ => new ConcurrentDictionary<string, EphemeralInstanceState>(StringComparer.Ordinal))
                [state.InstanceId] = state;
        }

        return Task.CompletedTask;
    }

    /// <summary>Exports live fallback state as durable snapshot rows.</summary>
    public Task<IReadOnlyList<EphemeralSnapshotRecord>> ListLiveAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var records = new List<EphemeralSnapshotRecord>();

        foreach (var instances in _services.Values)
        {
            foreach (var state in instances.Values)
            {
                if (state.ExpiresAt <= now)
                {
                    continue;
                }

                records.Add(new EphemeralSnapshotRecord(
                    state.ServiceKey,
                    state.InstanceId,
                    RedisEphemeralInstanceStore.Serialize(state),
                    state.ExpiresAt.ToUnixTimeMilliseconds()));
            }
        }

        return Task.FromResult<IReadOnlyList<EphemeralSnapshotRecord>>(records);
    }

    public Task<(int Online, int Offline)> CountAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var online = 0;
        var offline = 0;

        foreach (var instances in _services.Values)
        {
            foreach (var state in instances.Values)
            {
                if (state.ExpiresAt <= now)
                {
                    continue;
                }

                if (state.Instance.Enabled && state.Instance.Healthy)
                {
                    online++;
                }
                else
                {
                    offline++;
                }
            }
        }

        return Task.FromResult((online, offline));
    }
}
