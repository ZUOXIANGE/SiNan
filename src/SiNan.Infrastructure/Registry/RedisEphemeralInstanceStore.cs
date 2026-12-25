using System.Text.Json;
using SiNan.Application.Abstractions;
using SiNan.Domain.Registry;
using StackExchange.Redis;

namespace SiNan.Infrastructure.Registry;

/// <summary>
/// Redis backed ephemeral instance store. Instances live in a hash per service and
/// their expiry in a sorted set, so heartbeats only refresh a timestamp and never
/// touch the database. Expired instances are collected by
/// <see cref="EphemeralInstanceExpiryHostedService"/>.
/// </summary>
public sealed class RedisEphemeralInstanceStore(
    IConnectionMultiplexer connection,
    TimeProvider timeProvider) : IEphemeralInstanceStore
{
    private const string ExpiryKey = "sinan:registry:ephemeral:expiry";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record InstanceRecord(
        Guid ServiceId,
        string ServiceKey,
        string InstanceId,
        Guid EntityId,
        string Ip,
        int Port,
        double Weight,
        bool Healthy,
        bool Enabled,
        string ClusterName,
        Dictionary<string, string> Metadata,
        DateTimeOffset CreatedAt,
        DateTimeOffset ExpiresAt);

    public async Task UpsertAsync(
        ServiceDefinition service,
        ServiceInstance instance,
        string instanceId,
        TimeSpan timeToLive,
        CancellationToken cancellationToken = default)
    {
        var database = connection.GetDatabase();
        var expiresAt = timeProvider.GetUtcNow() + timeToLive;
        var record = ToRecord(service, instance, instanceId, expiresAt);

        await database.HashSetAsync(HashKey(service.ServiceKey), instanceId, JsonSerializer.Serialize(record, Json));
        await database.SortedSetAddAsync(ExpiryKey, Member(service.ServiceKey, instanceId), expiresAt.ToUnixTimeMilliseconds());
    }

    public async Task<EphemeralInstanceState?> RenewAsync(
        ServiceDefinition service,
        string instanceId,
        TimeSpan timeToLive,
        CancellationToken cancellationToken = default)
    {
        var database = connection.GetDatabase();
        var value = await database.HashGetAsync(HashKey(service.ServiceKey), instanceId);

        if (value.IsNullOrEmpty)
        {
            return null;
        }

        var record = JsonSerializer.Deserialize<InstanceRecord>(value.ToString(), Json);
        if (record is null || record.ExpiresAt <= timeProvider.GetUtcNow())
        {
            return null;
        }

        var renewed = record with { ExpiresAt = timeProvider.GetUtcNow() + timeToLive };
        await database.HashSetAsync(HashKey(service.ServiceKey), instanceId, JsonSerializer.Serialize(renewed, Json));
        await database.SortedSetAddAsync(ExpiryKey, Member(service.ServiceKey, instanceId), renewed.ExpiresAt.ToUnixTimeMilliseconds());

        return FromRecord(renewed);
    }

    public async Task<EphemeralInstanceState?> FindAsync(
        ServiceDefinition service,
        string instanceId,
        CancellationToken cancellationToken = default)
    {
        var value = await connection.GetDatabase().HashGetAsync(HashKey(service.ServiceKey), instanceId);
        if (value.IsNullOrEmpty)
        {
            return null;
        }

        var record = JsonSerializer.Deserialize<InstanceRecord>(value.ToString(), Json);
        return record is null || record.ExpiresAt <= timeProvider.GetUtcNow() ? null : FromRecord(record);
    }

    public async Task<EphemeralInstanceState?> FindAsync(
        ServiceDefinition service,
        string ip,
        int port,
        string clusterName,
        CancellationToken cancellationToken = default)
    {
        var states = await ListAsync(service, cancellationToken);
        return states.FirstOrDefault(state =>
            state.Instance.Ip == ip && state.Instance.Port == port && state.Instance.ClusterName == clusterName);
    }

    public async Task<IReadOnlyList<EphemeralInstanceState>> ListAsync(
        ServiceDefinition service,
        CancellationToken cancellationToken = default)
    {
        var entries = await connection.GetDatabase().HashGetAllAsync(HashKey(service.ServiceKey));
        var now = timeProvider.GetUtcNow();
        var states = new List<EphemeralInstanceState>(entries.Length);

        foreach (var entry in entries)
        {
            var record = JsonSerializer.Deserialize<InstanceRecord>(entry.Value.ToString(), Json);
            if (record is not null && record.ExpiresAt > now)
            {
                states.Add(FromRecord(record));
            }
        }

        return states;
    }

    public async Task<ExpiredEphemeralInstance?> RemoveAsync(
        string serviceKey,
        string instanceId,
        CancellationToken cancellationToken = default)
    {
        var database = connection.GetDatabase();
        var value = await database.HashGetAsync(HashKey(serviceKey), instanceId);

        await database.HashDeleteAsync(HashKey(serviceKey), instanceId);
        await database.SortedSetRemoveAsync(ExpiryKey, Member(serviceKey, instanceId));

        if (value.IsNullOrEmpty)
        {
            return null;
        }

        var record = JsonSerializer.Deserialize<InstanceRecord>(value.ToString(), Json);
        if (record is null)
        {
            return null;
        }

        var state = FromRecord(record);
        return new ExpiredEphemeralInstance(state.ServiceId, state.ServiceKey, state.InstanceId, state.Instance);
    }

    public async Task<IReadOnlyList<ExpiredEphemeralInstance>> ListExpiredAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        var database = connection.GetDatabase();
        var members = await database.SortedSetRangeByScoreAsync(
            ExpiryKey,
            stop: now.ToUnixTimeMilliseconds(),
            take: batchSize);

        var expired = new List<ExpiredEphemeralInstance>(members.Length);

        foreach (var member in members)
        {
            var parts = member.ToString().Split('|', 2);
            if (parts.Length != 2)
            {
                continue;
            }

            var value = await database.HashGetAsync(HashKey(parts[0]), parts[1]);
            if (value.IsNullOrEmpty)
            {
                await database.SortedSetRemoveAsync(ExpiryKey, member);
                continue;
            }

            var record = JsonSerializer.Deserialize<InstanceRecord>(value.ToString(), Json);
            if (record is null)
            {
                continue;
            }

            var state = FromRecord(record);
            expired.Add(new ExpiredEphemeralInstance(state.ServiceId, state.ServiceKey, state.InstanceId, state.Instance));
        }

        return expired;
    }

    /// <summary>
    /// Counts live instances without reading every service in turn: the expiry
    /// sorted set yields the live members in one call, and the hashes are read
    /// through a single pipelined batch instead of one round trip per service.
    /// </summary>
    public async Task<(int Online, int Offline)> CountAsync(CancellationToken cancellationToken = default)
    {
        var database = connection.GetDatabase();
        var now = timeProvider.GetUtcNow();

        var members = await database.SortedSetRangeByScoreAsync(
            ExpiryKey,
            start: now.ToUnixTimeMilliseconds() + 1);

        if (members.Length == 0)
        {
            return (0, 0);
        }

        var byService = new Dictionary<string, List<RedisValue>>(StringComparer.Ordinal);

        foreach (var member in members)
        {
            var parts = member.ToString().Split('|', 2);

            if (parts.Length != 2)
            {
                continue;
            }

            if (!byService.TryGetValue(parts[0], out var instanceIds))
            {
                instanceIds = [];
                byService[parts[0]] = instanceIds;
            }

            instanceIds.Add(parts[1]);
        }

        var batch = database.CreateBatch();
        var reads = byService
            .Select(entry => batch.HashGetAsync(HashKey(entry.Key), entry.Value.ToArray()))
            .ToArray();

        batch.Execute();

        var online = 0;
        var offline = 0;

        foreach (var entries in await Task.WhenAll(reads))
        {
            foreach (var entry in entries)
            {
                var record = JsonSerializer.Deserialize<InstanceRecord>(entry.ToString(), Json);

                if (record is null || record.ExpiresAt <= now)
                {
                    continue;
                }

                if (record.Enabled && record.Healthy)
                {
                    online++;
                }
                else
                {
                    offline++;
                }
            }
        }

        return (online, offline);
    }

    /// <summary>
    /// Returns every instance whose TTL has not elapsed as durable snapshot rows.
    /// Snapshot payloads are the same JSON as the Redis hash values, so restoring
    /// them requires no translation.
    /// </summary>
    public async Task<IReadOnlyList<EphemeralSnapshotRecord>> ListLiveAsync(CancellationToken cancellationToken = default)
    {
        var database = connection.GetDatabase();
        var now = timeProvider.GetUtcNow();

        var members = await database.SortedSetRangeByScoreAsync(
            ExpiryKey,
            start: now.ToUnixTimeMilliseconds() + 1);

        if (members.Length == 0)
        {
            return [];
        }

        var byService = new Dictionary<string, List<RedisValue>>(StringComparer.Ordinal);
        foreach (var member in members)
        {
            var parts = member.ToString().Split('|', 2);
            if (parts.Length != 2)
            {
                continue;
            }

            if (!byService.TryGetValue(parts[0], out var ids))
            {
                ids = [];
                byService[parts[0]] = ids;
            }

            ids.Add(parts[1]);
        }

        var batch = database.CreateBatch();
        var reads = byService
            .Select(entry => batch.HashGetAsync(HashKey(entry.Key), entry.Value.ToArray()))
            .ToArray();
        batch.Execute();

        var records = new List<EphemeralSnapshotRecord>();
        foreach (var entries in await Task.WhenAll(reads))
        {
            foreach (var entry in entries)
            {
                if (entry.IsNullOrEmpty)
                {
                    continue;
                }

                var record = JsonSerializer.Deserialize<InstanceRecord>(entry.ToString(), Json);
                if (record is not null && record.ExpiresAt > now)
                {
                    records.Add(new EphemeralSnapshotRecord(
                        record.ServiceKey,
                        record.InstanceId,
                        entry.ToString(),
                        record.ExpiresAt.ToUnixTimeMilliseconds()));
                }
            }
        }

        return records;
    }

    /// <summary>
    /// Restores snapshot rows into Redis after a Redis failure or restart.
    /// </summary>
    public async Task RestoreAsync(
        IReadOnlyList<EphemeralSnapshotRecord> records,
        CancellationToken cancellationToken = default)
    {
        if (records.Count == 0)
        {
            return;
        }

        var database = connection.GetDatabase();
        var batch = database.CreateBatch();
        var writes = new List<Task>();

        foreach (var record in records)
        {
            writes.Add(batch.HashSetAsync(HashKey(record.ServiceKey), record.InstanceId, record.Payload));
            writes.Add(batch.SortedSetAddAsync(ExpiryKey, Member(record.ServiceKey, record.InstanceId), record.ExpiresAtUnixMs));
        }

        batch.Execute();
        await Task.WhenAll(writes);
    }

    internal static EphemeralInstanceState? FromPayload(string payload)
    {
        var record = JsonSerializer.Deserialize<InstanceRecord>(payload, Json);
        return record is null ? null : FromRecord(record);
    }

    /// <summary>Serializes fallback state into the same format as Redis hash values.</summary>
    internal static string Serialize(EphemeralInstanceState state) => JsonSerializer.Serialize(
        new InstanceRecord(
            state.ServiceId,
            state.ServiceKey,
            state.InstanceId,
            state.Instance.Id,
            state.Instance.Ip,
            state.Instance.Port,
            state.Instance.Weight,
            state.Instance.Healthy,
            state.Instance.Enabled,
            state.Instance.ClusterName,
            state.Instance.Metadata,
            state.Instance.CreatedAt,
            state.ExpiresAt),
        Json);

    private static string HashKey(string serviceKey) => $"sinan:registry:ephemeral:{serviceKey}";

    private static string Member(string serviceKey, string instanceId) => $"{serviceKey}|{instanceId}";

    private static InstanceRecord ToRecord(
        ServiceDefinition service,
        ServiceInstance instance,
        string instanceId,
        DateTimeOffset expiresAt) => new(
        service.Id,
        service.ServiceKey,
        instanceId,
        instance.Id,
        instance.Ip,
        instance.Port,
        instance.Weight,
        instance.Healthy,
        instance.Enabled,
        instance.ClusterName,
        instance.Metadata,
        instance.CreatedAt,
        expiresAt);

    private static EphemeralInstanceState FromRecord(InstanceRecord record)
    {
        var instance = new ServiceInstance(
            record.EntityId,
            record.ServiceId,
            record.Ip,
            record.Port,
            record.Weight,
            record.Healthy,
            record.Enabled,
            ephemeral: true,
            record.ClusterName,
            record.Metadata,
            record.CreatedAt);

        return new EphemeralInstanceState(record.ServiceId, record.ServiceKey, record.InstanceId, instance, record.ExpiresAt);
    }
}
