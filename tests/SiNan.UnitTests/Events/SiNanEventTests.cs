using SiNan.Shared.Events;
using Xunit;

namespace SiNan.UnitTests.Events;

public class SiNanEventTests
{
    private static SiNanEvent CreateEvent(string eventType) => new(
        Guid.NewGuid().ToString("n"),
        eventType,
        "public",
        "resource",
        1,
        DateTimeOffset.UtcNow,
        "tests",
        null,
        "{}");

    [Theory]
    [InlineData("configuration.published", true, false)]
    [InlineData("configuration.rolled_back", true, false)]
    [InlineData("registry.instance.registered", false, true)]
    public void Event_domains_are_classified_by_prefix(string eventType, bool isConfiguration, bool isRegistry)
    {
        var integrationEvent = CreateEvent(eventType);

        Assert.Equal(isConfiguration, integrationEvent.IsConfigurationEvent);
        Assert.Equal(isRegistry, integrationEvent.IsRegistryEvent);
    }
}
