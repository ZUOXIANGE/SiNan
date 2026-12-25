using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SiNan.Application.Abstractions;
using SiNan.Domain.Registry;
using SiNan.Shared.Diagnostics;
using StackExchange.Redis;

namespace SiNan.Infrastructure.Registry;

/// <summary>
/// Decorates the Redis ephemeral store with a PostgreSQL snapshot backed
/// degraded mode (risk R5). When Redis is unreachable, live instances are
/// loaded from the last durable snapshot and operations continue against the
/// in-memory fallback; once Redis recovers its state is replayed back.
/// </summary>
public sealed class ResilientEphemeralInstanceStore(
    RedisEphemeralInstanceStore primary,
    InMemoryEphemeralInstanceStore fallback,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<ResilientEphemeralInstanceStore> logger) : IEphemeralInstanceStore
{
    private readonly SemaphoreSlim _transition = new(1, 1);
    private volatile bool _degraded;

    public bool IsDegraded => _degraded;

    public Task UpsertAsync(
        ServiceDefinition service,
        ServiceInstance instance,
        string instanceId,
        TimeSpan timeToLive,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            () => primary.UpsertAsync(service, instance, instanceId, timeToLive, cancellationToken),
            () => fallback.UpsertAsync(service, instance, instanceId, timeToLive, cancellationToken),
            cancellationToken);

    public Task<EphemeralInstanceState?> RenewAsync(
        ServiceDefinition service,
        string instanceId,
        TimeSpan timeToLive,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            () => primary.RenewAsync(service, instanceId, timeToLive, cancellationToken),
            () => fallback.RenewAsync(service, instanceId, timeToLive, cancellationToken),
            cancellationToken);

    public Task<EphemeralInstanceState?> FindAsync(
        ServiceDefinition service,
        string instanceId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            () => primary.FindAsync(service, instanceId, cancellationToken),
            () => fallback.FindAsync(service, instanceId, cancellationToken),
            cancellationToken);

    public Task<EphemeralInstanceState?> FindAsync(
        ServiceDefinition service,
        string ip,
        int port,
        string clusterName,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            () => primary.FindAsync(service, ip, port, clusterName, cancellationToken),
            () => fallback.FindAsync(service, ip, port, clusterName, cancellationToken),
            cancellationToken);

    public Task<IReadOnlyList<EphemeralInstanceState>> ListAsync(
        ServiceDefinition service,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            () => primary.ListAsync(service, cancellationToken),
            () => fallback.ListAsync(service, cancellationToken),
            cancellationToken);

    public Task<ExpiredEphemeralInstance?> RemoveAsync(
        string serviceKey,
        string instanceId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            () => primary.RemoveAsync(serviceKey, instanceId, cancellationToken),
            () => fallback.RemoveAsync(serviceKey, instanceId, cancellationToken),
            cancellationToken);

    public Task<IReadOnlyList<ExpiredEphemeralInstance>> ListExpiredAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            () => primary.ListExpiredAsync(now, batchSize, cancellationToken),
            () => fallback.ListExpiredAsync(now, batchSize, cancellationToken),
            cancellationToken);

    public Task<(int Online, int Offline)> CountAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            () => primary.CountAsync(cancellationToken),
            () => fallback.CountAsync(cancellationToken),
            cancellationToken);

    /// <summary>
    /// Attempts to restore Redis from the last durable snapshot (or the degraded
    /// fallback, whichever is newer) and switch back to the primary store.
    /// </summary>
    public async Task<bool> TryRecoverAsync(CancellationToken cancellationToken = default)
    {
        if (!_degraded)
        {
            return true;
        }

        await _transition.WaitAsync(cancellationToken);
        try
        {
            if (!_degraded)
            {
                return true;
            }

            var fallbackRecords = await fallback.ListLiveAsync(cancellationToken);
            await primary.RestoreAsync(fallbackRecords, cancellationToken);
            await primary.CountAsync(cancellationToken);

            using (var scope = scopeFactory.CreateScope())
            {
                var store = scope.ServiceProvider.GetRequiredService<IEphemeralSnapshotStore>();
                await store.SaveAsync(fallbackRecords, cancellationToken);
            }

            _degraded = false;
            logger.LogInformation(
                "Redis recovered; replayed {Count} ephemeral instances from the durable snapshot.",
                fallbackRecords.Count);
            return true;
        }
        catch (Exception exception) when (IsRedisFailure(exception))
        {
            return false;
        }
        finally
        {
            _transition.Release();
        }
    }

    /// <summary>Persists the current live ephemeral instances into PostgreSQL.</summary>
    public async Task SnapshotAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<EphemeralSnapshotRecord> records;

        if (_degraded)
        {
            records = await fallback.ListLiveAsync(cancellationToken);
        }
        else
        {
            try
            {
                records = await primary.ListLiveAsync(cancellationToken);
            }
            catch (Exception exception) when (IsRedisFailure(exception))
            {
                await EnterDegradedAsync(cancellationToken);
                records = await fallback.ListLiveAsync(cancellationToken);
            }
        }

        using var scope = scopeFactory.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IEphemeralSnapshotStore>();
        await store.SaveAsync(records, cancellationToken);
    }

    private async Task ExecuteAsync(
        Func<Task> redis,
        Func<Task> degraded,
        CancellationToken cancellationToken)
    {
        if (!_degraded)
        {
            try
            {
                await redis();
                return;
            }
            catch (Exception exception) when (IsRedisFailure(exception))
            {
                await EnterDegradedAsync(cancellationToken);
            }
        }

        SiNanMetrics.EphemeralFallbackCount.Add(1);
        await degraded();
    }

    private async Task<T> ExecuteAsync<T>(
        Func<Task<T>> redis,
        Func<Task<T>> degraded,
        CancellationToken cancellationToken)
    {
        if (!_degraded)
        {
            try
            {
                return await redis();
            }
            catch (Exception exception) when (IsRedisFailure(exception))
            {
                await EnterDegradedAsync(cancellationToken);
            }
        }

        SiNanMetrics.EphemeralFallbackCount.Add(1);
        return await degraded();
    }

    private async Task EnterDegradedAsync(CancellationToken cancellationToken)
    {
        await _transition.WaitAsync(cancellationToken);
        try
        {
            if (_degraded)
            {
                return;
            }

            _degraded = true;
            SiNanMetrics.EphemeralFallbackCount.Add(1);
            logger.LogWarning("Redis is unavailable; serving ephemeral instances from the durable snapshot fallback.");

            using var scope = scopeFactory.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<IEphemeralSnapshotStore>();
            var live = await store.LoadLiveAsync(timeProvider.GetUtcNow().ToUnixTimeMilliseconds(), cancellationToken);
            await fallback.RestoreAsync(live, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to load the ephemeral instance snapshot fallback; continuing with an empty fallback.");
        }
        finally
        {
            _transition.Release();
        }
    }

    private static bool IsRedisFailure(Exception exception) =>
        exception is RedisException or RedisConnectionException or TimeoutException or IOException;
}
