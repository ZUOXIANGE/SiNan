using SiNan.Domain.Registry;
using SiNan.Infrastructure.Registry;
using Xunit;

namespace SiNan.UnitTests.Registry;

public class InMemoryEphemeralInstanceStoreTests
{
    private sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now += delta;
    }

    private static ServiceDefinition CreateService() =>
        new(Guid.NewGuid(), "public", "DEFAULT_GROUP", "orders", true, DateTimeOffset.UtcNow);

    private static ServiceInstance CreateInstance() => new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        "10.0.0.1",
        8080,
        1.0,
        healthy: true,
        enabled: true,
        ephemeral: true,
        "DEFAULT",
        new Dictionary<string, string>(),
        DateTimeOffset.UtcNow);

    [Fact]
    public async Task Instances_expire_without_heartbeat_and_renew_with_it()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = new InMemoryEphemeralInstanceStore(time);
        var service = CreateService();
        var instance = CreateInstance();

        await store.UpsertAsync(service, instance, "10.0.0.1#8080#DEFAULT#DEFAULT_GROUP@@orders", TimeSpan.FromSeconds(10));

        Assert.Single(await store.ListAsync(service));

        time.Advance(TimeSpan.FromSeconds(11));

        Assert.Empty(await store.ListAsync(service));
        Assert.Null(await store.RenewAsync(service, "10.0.0.1#8080#DEFAULT#DEFAULT_GROUP@@orders", TimeSpan.FromSeconds(10)));

        await store.UpsertAsync(service, instance, "10.0.0.1#8080#DEFAULT#DEFAULT_GROUP@@orders", TimeSpan.FromSeconds(10));
        time.Advance(TimeSpan.FromSeconds(5));

        var renewed = await store.RenewAsync(service, "10.0.0.1#8080#DEFAULT#DEFAULT_GROUP@@orders", TimeSpan.FromSeconds(10));
        Assert.NotNull(renewed);

        time.Advance(TimeSpan.FromSeconds(6));
        Assert.Single(await store.ListAsync(service));
    }

    [Fact]
    public async Task Expired_instances_are_reported_and_can_be_removed()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var store = new InMemoryEphemeralInstanceStore(time);
        var service = CreateService();
        var instance = CreateInstance();
        const string instanceId = "10.0.0.1#8080#DEFAULT#DEFAULT_GROUP@@orders";

        await store.UpsertAsync(service, instance, instanceId, TimeSpan.FromSeconds(5));
        time.Advance(TimeSpan.FromSeconds(6));

        var expired = await store.ListExpiredAsync(time.GetUtcNow(), 10);
        Assert.Single(expired);
        Assert.Equal(instanceId, expired[0].InstanceId);

        var removed = await store.RemoveAsync(service.ServiceKey, instanceId);
        Assert.NotNull(removed);
        Assert.Empty(await store.ListAsync(service));
    }

    [Fact]
    public async Task Instances_can_be_found_by_coordinates()
    {
        var store = new InMemoryEphemeralInstanceStore(TimeProvider.System);
        var service = CreateService();
        var instance = CreateInstance();

        await store.UpsertAsync(service, instance, "id-1", TimeSpan.FromSeconds(30));

        var found = await store.FindAsync(service, "10.0.0.1", 8080, "DEFAULT");
        Assert.NotNull(found);
        Assert.Equal("id-1", found!.InstanceId);

        Assert.Null(await store.FindAsync(service, "10.0.0.2", 8080, "DEFAULT"));
    }
}
