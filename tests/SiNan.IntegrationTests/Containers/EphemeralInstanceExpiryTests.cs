using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Application.Abstractions;
using SiNan.Domain.Registry;
using Xunit;

namespace SiNan.IntegrationTests.Containers;

/// <summary>
/// End to end TTL behaviour with the Redis store: an instance that stops
/// sending heartbeats disappears from discovery and publishes an expiry change.
/// </summary>
public class EphemeralInstanceExpiryTests(SharedStateFixture fixture) : IClassFixture<SharedStateFixture>
{
    [RequiresContainersFact]
    public async Task An_instance_without_heartbeats_expires_and_publishes_the_change()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        using var node = fixture.CreateNode(
            "expiry",
            configure: builder =>
            {
                builder.UseSetting("Registry:EphemeralInstanceTtlSeconds", "2");
                builder.UseSetting("Registry:ExpiryScanIntervalSeconds", "1");
            });

        using var admin = await TestAdmin.CreateAsync(node);

        var notifier = node.Services.GetRequiredService<IInstanceChangeNotifier>();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(40));

        var expired = new TaskCompletionSource<InstanceChangeEvent>(TaskCreationOptions.RunContinuationsAsynchronously);

        var reader = Task.Run(async () =>
        {
            await foreach (var change in notifier.SubscribeAllAsync(cancellation.Token))
            {
                if (change.ChangeType == InstanceChangeType.Expired)
                {
                    expired.TrySetResult(change);
                    return;
                }
            }
        }, cancellation.Token);

        await Task.Delay(TimeSpan.FromSeconds(1));

        var serviceName = $"expiry-{Guid.NewGuid():n}";
        var serviceId = await TestAdmin.CreateServiceAsync(admin, serviceName);
        await TestAdmin.RegisterInstanceAsync(admin, serviceId, 18099);

        var before = await TestAdmin.DiscoverPortsAsync(admin, serviceId);
        Assert.Contains(18099, before);

        var finished = await Task.WhenAny(expired.Task, Task.Delay(TimeSpan.FromSeconds(20)));
        Assert.True(finished == expired.Task, "no expiry change was published");

        var change = await expired.Task;
        Assert.Contains(serviceName, change.ServiceKey, StringComparison.Ordinal);

        await Task.Delay(TimeSpan.FromSeconds(1));
        var after = await TestAdmin.DiscoverPortsAsync(admin, serviceId);
        Assert.DoesNotContain(18099, after);

        await cancellation.CancelAsync();

        try
        {
            await reader;
        }
        catch (OperationCanceledException)
        {
        }
    }
}
