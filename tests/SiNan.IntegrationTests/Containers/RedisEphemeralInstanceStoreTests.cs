using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using SiNan.Application.Abstractions;
using SiNan.Domain.Registry;
using Xunit;

namespace SiNan.IntegrationTests.Containers;

/// <summary>
/// The Redis backed ephemeral instance store: heartbeats only refresh a TTL, the
/// expiry scan reports instances whose TTL elapsed, and a removal returns the
/// state so the caller can publish the change.
/// </summary>
public class RedisEphemeralInstanceStoreTests(SharedStateFixture fixture) : IClassFixture<SharedStateFixture>
{
    [RequiresContainersFact]
    public async Task Instances_are_stored_renewed_and_removed()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        using var node = fixture.CreateNode("redis-store");
        using var client = node.CreateClient();

        var store = node.Services.GetRequiredService<IEphemeralInstanceStore>();
        var now = node.Services.GetRequiredService<TimeProvider>().GetUtcNow();

        var service = new ServiceDefinition(
            Guid.NewGuid(),
            "public",
            "DEFAULT_GROUP",
            $"store-{Guid.NewGuid():n}",
            isEphemeral: true,
            now);

        var instance = new ServiceInstance(
            Guid.NewGuid(),
            service.Id,
            "127.0.0.1",
            18080,
            1.0,
            healthy: true,
            enabled: true,
            ephemeral: true,
            "DEFAULT",
            new Dictionary<string, string> { ["zone"] = "a" },
            now);

        var instanceId = instance.BuildInstanceId(service);

        await store.UpsertAsync(service, instance, instanceId, TimeSpan.FromSeconds(30));

        var found = await store.FindAsync(service, instanceId);
        Assert.NotNull(found);
        Assert.Equal(instanceId, found!.InstanceId);
        Assert.Equal("a", found.Instance.Metadata["zone"]);

        var listed = await store.ListAsync(service);
        Assert.Single(listed);

        var byAddress = await store.FindAsync(service, "127.0.0.1", 18080, "DEFAULT");
        Assert.NotNull(byAddress);

        // A heartbeat only extends the expiry; it never touches the database.
        var renewed = await store.RenewAsync(service, instanceId, TimeSpan.FromSeconds(120));
        Assert.NotNull(renewed);
        Assert.True(renewed!.ExpiresAt > found.ExpiresAt);

        var removed = await store.RemoveAsync(service.ServiceKey, instanceId);
        Assert.NotNull(removed);
        Assert.Equal(instanceId, removed!.InstanceId);
        Assert.Null(await store.FindAsync(service, instanceId));
        Assert.Empty(await store.ListAsync(service));
    }

    [RequiresContainersFact]
    public async Task An_instance_whose_ttl_elapsed_is_reported_by_the_expiry_scan()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        // The expiry hosted service would remove the instance before the store is
        // asked to report it, so this test keeps the scan out of the way.
        using var node = fixture.CreateNode(
            "redis-expiry",
            configure: builder => builder.UseSetting("Registry:ExpiryScanIntervalSeconds", "600"));
        using var client = node.CreateClient();

        var store = node.Services.GetRequiredService<IEphemeralInstanceStore>();
        var timeProvider = node.Services.GetRequiredService<TimeProvider>();
        var now = timeProvider.GetUtcNow();

        var service = new ServiceDefinition(
            Guid.NewGuid(),
            "public",
            "DEFAULT_GROUP",
            $"expiry-{Guid.NewGuid():n}",
            isEphemeral: true,
            now);

        var instance = new ServiceInstance(
            Guid.NewGuid(),
            service.Id,
            "127.0.0.1",
            18081,
            1.0,
            healthy: true,
            enabled: true,
            ephemeral: true,
            "DEFAULT",
            new Dictionary<string, string>(),
            now);

        var instanceId = instance.BuildInstanceId(service);
        await store.UpsertAsync(service, instance, instanceId, TimeSpan.FromSeconds(1));

        // Reading before the TTL elapsed must still return the instance.
        Assert.NotNull(await store.FindAsync(service, instanceId));

        await Task.Delay(TimeSpan.FromSeconds(1.5));

        Assert.Null(await store.FindAsync(service, instanceId));

        var expired = await store.ListExpiredAsync(timeProvider.GetUtcNow(), 50);
        Assert.Contains(expired, item => item.InstanceId == instanceId);

        var removed = await store.RemoveAsync(service.ServiceKey, instanceId);
        Assert.NotNull(removed);
    }

    [RequiresContainersFact]
    public async Task Counting_reports_online_and_offline_instances_without_reading_every_service()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        using var node = fixture.CreateNode(
            "redis-count",
            configure: builder => builder.UseSetting("Registry:ExpiryScanIntervalSeconds", "600"));

        using var client = node.CreateClient();

        var store = node.Services.GetRequiredService<IEphemeralInstanceStore>();
        var now = node.Services.GetRequiredService<TimeProvider>().GetUtcNow();

        var before = await store.CountAsync();

        var service = new ServiceDefinition(
            Guid.NewGuid(),
            "public",
            "DEFAULT_GROUP",
            $"count-{Guid.NewGuid():n}",
            isEphemeral: true,
            now);

        var instances = new[]
        {
            (Port: 18101, Healthy: true, Enabled: true),
            (Port: 18102, Healthy: false, Enabled: true),
            (Port: 18103, Healthy: true, Enabled: false)
        };

        foreach (var candidate in instances)
        {
            var instance = new ServiceInstance(
                Guid.NewGuid(),
                service.Id,
                "127.0.0.1",
                candidate.Port,
                1.0,
                candidate.Healthy,
                candidate.Enabled,
                ephemeral: true,
                "DEFAULT",
                new Dictionary<string, string>(),
                now);

            await store.UpsertAsync(service, instance, instance.BuildInstanceId(service), TimeSpan.FromMinutes(5));
        }

        var after = await store.CountAsync();

        Assert.Equal(before.Online + 1, after.Online);
        Assert.Equal(before.Offline + 2, after.Offline);
    }
}
