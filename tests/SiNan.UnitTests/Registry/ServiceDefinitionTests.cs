using SiNan.Domain.Primitives;
using SiNan.Domain.Registry;
using Xunit;

namespace SiNan.UnitTests.Registry;

public class ServiceDefinitionTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public void Service_uses_nacos_style_names_and_keys()
    {
        var service = new ServiceDefinition(Guid.NewGuid(), "public", "DEFAULT_GROUP", "orders", true, Now);

        Assert.Equal("DEFAULT_GROUP@@orders", service.GroupedName);
        Assert.Equal("public@@DEFAULT_GROUP@@orders", service.ServiceKey);
        Assert.True(service.IsEphemeral);
    }

    [Fact]
    public void Persistent_instances_are_rejected_on_ephemeral_services()
    {
        var service = new ServiceDefinition(Guid.NewGuid(), "public", "DEFAULT_GROUP", "orders", true, Now);

        var exception = Assert.Throws<DomainException>(() => service.EnsureInstanceKindAllowed(instanceIsEphemeral: false));

        Assert.Equal("service.ephemeral_conflict", exception.Code);
        Assert.Contains("is ephemeral service, can't register persistent instance", exception.Message);
    }

    [Fact]
    public void Ephemeral_instances_are_allowed_on_persistent_services()
    {
        var service = new ServiceDefinition(Guid.NewGuid(), "public", "DEFAULT_GROUP", "orders", false, Now);

        service.EnsureInstanceKindAllowed(instanceIsEphemeral: true);
        service.EnsureInstanceKindAllowed(instanceIsEphemeral: false);
    }

    [Fact]
    public void Protection_threshold_must_be_a_ratio()
    {
        var service = new ServiceDefinition(Guid.NewGuid(), "public", "DEFAULT_GROUP", "orders", true, Now);

        service.SetProtectionThreshold(0.5, Now);
        Assert.Equal(0.5, service.ProtectionThreshold);

        Assert.Throws<DomainException>(() => service.SetProtectionThreshold(1.5, Now));
    }
}
