using Microsoft.Extensions.DependencyInjection;
using SiNan.Application.Abstractions;
using SiNan.Infrastructure.Caching;
using SiNan.Shared.Events;
using StackExchange.Redis;
using Xunit;

namespace SiNan.IntegrationTests.Containers;

/// <summary>
/// Configuration and registry events must travel on separate Redis channels
/// (ADR-0003); a leaked event would wake subscribers of the other domain.
/// </summary>
public class RedisEventChannelTests(SharedStateFixture fixture) : IClassFixture<SharedStateFixture>
{
    // Documented in docs/architecture/database-design.md.
    private const string ConfigurationChannel = "sinan.events.configuration";
    private const string RegistryChannel = "sinan.events.registry";

    [RequiresContainersFact]
    public async Task Configuration_and_registry_events_stay_on_their_own_channel()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        using var node = fixture.CreateNode("event-bus");
        using var client = node.CreateClient();

        var eventBus = node.Services.GetRequiredService<IEventBus>();
        var connection = await node.Services.GetRequiredService<RedisConnectionProvider>().GetConnectionAsync();
        var subscriber = connection.GetSubscriber();

        var configurationEvents = new List<string>();
        var registryEvents = new List<string>();

        Action<RedisChannel, RedisValue> configurationHandler = (_, value) =>
        {
            lock (configurationEvents)
            {
                configurationEvents.Add(value.ToString());
            }
        };

        Action<RedisChannel, RedisValue> registryHandler = (_, value) =>
        {
            lock (registryEvents)
            {
                registryEvents.Add(value.ToString());
            }
        };

        await subscriber.SubscribeAsync(RedisChannel.Literal(ConfigurationChannel), configurationHandler);
        await subscriber.SubscribeAsync(RedisChannel.Literal(RegistryChannel), registryHandler);

        try
        {
            var now = DateTimeOffset.UtcNow;

            await eventBus.PublishAsync(new SiNanEvent(
                Guid.NewGuid().ToString("n"),
                "configuration.published",
                "Nacos",
                "resource",
                1,
                now,
                "SiNan.Configuration@event-bus",
                null,
                "{}"));

            await eventBus.PublishAsync(new SiNanEvent(
                Guid.NewGuid().ToString("n"),
                "registry.instance.registered",
                "public",
                "resource",
                1,
                now,
                "SiNan.Registry@event-bus",
                null,
                "{}"));

            await Task.Delay(TimeSpan.FromSeconds(1));

            lock (configurationEvents)
            {
                Assert.Contains(configurationEvents, value => value.Contains("configuration.published", StringComparison.Ordinal));
                Assert.DoesNotContain(configurationEvents, value => value.Contains("registry.instance.registered", StringComparison.Ordinal));
            }

            lock (registryEvents)
            {
                Assert.Contains(registryEvents, value => value.Contains("registry.instance.registered", StringComparison.Ordinal));
                Assert.DoesNotContain(registryEvents, value => value.Contains("configuration.published", StringComparison.Ordinal));
            }
        }
        finally
        {
            await subscriber.UnsubscribeAsync(RedisChannel.Literal(ConfigurationChannel), configurationHandler);
            await subscriber.UnsubscribeAsync(RedisChannel.Literal(RegistryChannel), registryHandler);
        }
    }
}
