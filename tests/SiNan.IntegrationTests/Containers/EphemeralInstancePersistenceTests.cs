using Microsoft.Extensions.DependencyInjection;
using SiNan.Application.Abstractions;
using SiNan.Domain.Registry;
using SiNan.Infrastructure.Registry;
using StackExchange.Redis;
using Xunit;

namespace SiNan.IntegrationTests.Containers;

/// <summary>
/// Risk R5: live ephemeral instances are periodically snapshotted to PostgreSQL
/// so that a Redis outage or restart does not lose service discovery state.
/// </summary>
public class EphemeralInstancePersistenceTests(SharedStateFixture fixture) : IClassFixture<SharedStateFixture>
{
    [RequiresContainersFact]
    public async Task Snapshot_is_persisted_and_restored_after_redis_data_loss()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        using var node = fixture.CreateNode(
            "snapshot-node",
            configure: builder => builder.UseSetting("Registry:SnapshotIntervalSeconds", "1"));

        using var scope = node.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IEphemeralInstanceStore>();
        var primary = scope.ServiceProvider.GetRequiredService<RedisEphemeralInstanceStore>();
        var snapshotStore = scope.ServiceProvider.GetRequiredService<IEphemeralSnapshotStore>();
        var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var now = timeProvider.GetUtcNow();

        var service = new ServiceDefinition(
            Guid.NewGuid(),
            "public",
            "DEFAULT_GROUP",
            $"snapshot-{Guid.NewGuid():n}",
            isEphemeral: true,
            now);

        var instance = new ServiceInstance(
            Guid.NewGuid(),
            service.Id,
            "127.0.0.1",
            18701,
            1.0,
            true,
            true,
            ephemeral: true,
            "DEFAULT",
            new Dictionary<string, string>(),
            now);

        var instanceId = instance.BuildInstanceId(service);
        await store.UpsertAsync(service, instance, instanceId, TimeSpan.FromMinutes(5));

        EphemeralSnapshotRecord? snapshot = null;
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(20);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var live = await snapshotStore.LoadLiveAsync(now.ToUnixTimeMilliseconds());
            snapshot = live.FirstOrDefault(record => record.InstanceId == instanceId);
            if (snapshot is not null)
            {
                break;
            }

            await Task.Delay(200);
        }

        Assert.NotNull(snapshot);

        // Simulate Redis losing its data (restart / flush) by deleting the keys.
        var connection = await ConnectionMultiplexer.ConnectAsync(fixture.RedisConnectionString);
        var database = connection.GetDatabase();
        var keys = await connection.GetServer(connection.GetEndPoints()[0]).KeysAsync().ToArrayAsync();
        if (keys.Length > 0)
        {
            await database.KeyDeleteAsync(keys);
        }

        Assert.Empty(await primary.ListAsync(service));

        // Startup restore replays the durable snapshot into Redis.
        await primary.RestoreAsync([snapshot]);
        var restored = await store.FindAsync(service, instanceId);
        Assert.NotNull(restored);
        Assert.Equal(18701, restored.Instance.Port);
    }

    [RequiresContainersFact]
    public async Task Degraded_mode_serves_live_instances_from_the_snapshot_when_redis_is_unreachable()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        using var node = fixture.CreateNode(
            "degraded-node",
            configure: builder => builder.UseSetting("Registry:SnapshotIntervalSeconds", "600"));

        using var scope = node.Services.CreateScope();
        var snapshotStore = scope.ServiceProvider.GetRequiredService<IEphemeralSnapshotStore>();
        var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var now = timeProvider.GetUtcNow();

        var service = new ServiceDefinition(
            Guid.NewGuid(),
            "public",
            "DEFAULT_GROUP",
            $"degraded-{Guid.NewGuid():n}",
            isEphemeral: true,
            now);

        var instance = new ServiceInstance(
            Guid.NewGuid(),
            service.Id,
            "127.0.0.1",
            18702,
            1.0,
            true,
            true,
            ephemeral: true,
            "DEFAULT",
            new Dictionary<string, string>(),
            now);

        var instanceId = instance.BuildInstanceId(service);
        var payload = RedisEphemeralInstanceStore.Serialize(new EphemeralInstanceState(
            service.Id,
            service.ServiceKey,
            instanceId,
            instance,
            now.AddMinutes(5)));

        await snapshotStore.SaveAsync(
            [new EphemeralSnapshotRecord(service.ServiceKey, instanceId, payload, now.AddMinutes(5).ToUnixTimeMilliseconds())]);

        // A Redis endpoint that refuses connections triggers the degraded path.
        var deadRedis = await ConnectionMultiplexer.ConnectAsync("127.0.0.1:6399,connectTimeout=200,abortConnect=false");
        var fallback = new InMemoryEphemeralInstanceStore(timeProvider);
        var resilient = new ResilientEphemeralInstanceStore(
            new RedisEphemeralInstanceStore(deadRedis, timeProvider),
            fallback,
            scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            timeProvider,
            scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ResilientEphemeralInstanceStore>>());

        var found = await resilient.FindAsync(service, instanceId);
        Assert.NotNull(found);
        Assert.Equal(18702, found.Instance.Port);
        Assert.True(resilient.IsDegraded);
    }
}
