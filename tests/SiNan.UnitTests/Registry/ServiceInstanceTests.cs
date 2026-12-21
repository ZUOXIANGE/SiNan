using SiNan.Domain.Primitives;
using SiNan.Domain.Registry;
using Xunit;

namespace SiNan.UnitTests.Registry;

public class ServiceInstanceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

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
        new Dictionary<string, string> { ["version"] = "1" },
        Now);

    [Fact]
    public void Instance_id_follows_the_nacos_format()
    {
        var service = new ServiceDefinition(Guid.NewGuid(), "public", "DEFAULT_GROUP", "orders", true, Now);
        var instance = CreateInstance();

        Assert.Equal("10.0.0.1#8080#DEFAULT#DEFAULT_GROUP@@orders", instance.BuildInstanceId(service));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(70000)]
    public void Invalid_ports_are_rejected(int port) =>
        Assert.Throws<DomainException>(() => new ServiceInstance(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "10.0.0.1",
            port,
            1.0,
            true,
            true,
            true,
            "DEFAULT",
            new Dictionary<string, string>(),
            Now));

    [Fact]
    public void Update_changes_weight_enabled_cluster_and_metadata()
    {
        var instance = CreateInstance();

        instance.Update(2.5, enabled: false, "shanghai", new Dictionary<string, string> { ["a"] = "b" }, Now);

        Assert.Equal(2.5, instance.Weight);
        Assert.False(instance.Enabled);
        Assert.Equal("shanghai", instance.ClusterName);
        Assert.Equal("b", instance.Metadata["a"]);
    }

    [Fact]
    public void Health_state_can_be_updated()
    {
        var instance = CreateInstance();

        instance.SetHealthy(false, Now);

        Assert.False(instance.Healthy);
    }
}
