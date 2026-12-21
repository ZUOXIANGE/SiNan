using RedNb.Nacos;
using RedNb.Nacos.Config;
using RedNb.Nacos.Grpc;
using RedNb.Nacos.Naming;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Nacos;

/// <summary>
/// Compatibility tests that drive SiNan with the RedNb.Nacos client SDK over real
/// gRPC and HTTP sockets, with authentication enabled (Nacos 3.3 default).
/// </summary>
public class NacosSdkTests(NacosHostFixture fixture) : IClassFixture<NacosHostFixture>
{
    private sealed class CallbackListener(Action<ConfigInfo> callback) : IConfigChangeListener
    {
        public void OnReceiveConfigInfo(ConfigInfo configInfo) => callback(configInfo);
    }

    [RequiresPostgresFact]
    public async Task Configuration_publish_get_listen_and_remove_work_with_the_sdk()
    {
        Assert.True(fixture.IsAvailable);
        await fixture.EnsureAdminAsync();

        var options = fixture.CreateOptions();
        var dataId = $"app-{Guid.NewGuid():n}.yaml";

        await using var publisher = await NacosGrpcFactory.CreateConfigServiceAsync(options);
        await using var subscriber = await NacosGrpcFactory.CreateConfigServiceAsync(options);

        Assert.True(await publisher.PublishConfigAsync(dataId, "DEFAULT_GROUP", "server:\n  port: 8080\n", "yaml"));

        var content = await subscriber.GetConfigAsync(dataId, "DEFAULT_GROUP", 5000);
        Assert.Contains("port: 8080", content);

        var updates = new List<string?>();
        var signal = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var listener = new CallbackListener(info =>
        {
            updates.Add(info.Content);
            signal.TrySetResult(info.Content);
        });

        await subscriber.AddListenerAsync(dataId, "DEFAULT_GROUP", listener);
        await Task.Delay(300);

        Assert.True(await publisher.PublishConfigAsync(dataId, "DEFAULT_GROUP", "server:\n  port: 9090\n", "yaml"));

        var pushed = await WaitAsync(signal.Task, TimeSpan.FromSeconds(30));
        Assert.Contains("port: 9090", pushed);

        Assert.True(await publisher.RemoveConfigAsync(dataId, "DEFAULT_GROUP"));

        var afterRemove = await subscriber.GetConfigAsync(dataId, "DEFAULT_GROUP", 5000);
        Assert.Null(afterRemove);
    }

    [RequiresPostgresFact]
    public async Task Naming_register_query_subscribe_and_deregister_work_with_the_sdk()
    {
        Assert.True(fixture.IsAvailable);
        await fixture.EnsureAdminAsync();

        var options = fixture.CreateOptions();
        var serviceName = $"orders-{Guid.NewGuid():n}";

        await using var registrar = await NacosGrpcFactory.CreateNamingServiceAsync(options);
        await using var observer = await NacosGrpcFactory.CreateNamingServiceAsync(options);

        await registrar.RegisterInstanceAsync(serviceName, "DEFAULT_GROUP", "127.0.0.1", 18080);
        await Task.Delay(500);

        var instances = await observer.GetAllInstancesAsync(serviceName, "DEFAULT_GROUP", false);
        Assert.Contains(instances, instance => instance.Port == 18080 && instance.Healthy);

        // The SDK raises an initial event from the subscribe response, so the signal
        // only completes once a pushed event actually carries the new instance.
        var change = new TaskCompletionSource<IInstancesChangeEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        await observer.SubscribeAsync(
            serviceName,
            "DEFAULT_GROUP",
            @event =>
            {
                if (@event.Instances.Any(instance => instance.Port == 18081))
                {
                    change.TrySetResult(@event);
                }
            });
        await Task.Delay(300);

        await registrar.RegisterInstanceAsync(serviceName, "DEFAULT_GROUP", "127.0.0.1", 18081);

        var pushed = await WaitAsync(change.Task, TimeSpan.FromSeconds(30));
        Assert.Contains(pushed.Instances, instance => instance.Port == 18081);

        await registrar.DeregisterInstanceAsync(serviceName, "DEFAULT_GROUP", "127.0.0.1", 18080);
        await Task.Delay(500);

        var remaining = await observer.GetAllInstancesAsync(serviceName, "DEFAULT_GROUP", false);
        Assert.DoesNotContain(remaining, instance => instance.Port == 18080);
    }

    [RequiresPostgresFact]
    public async Task Unauthenticated_clients_are_rejected()
    {
        Assert.True(fixture.IsAvailable);
        await fixture.EnsureAdminAsync();

        var anonymous = new NacosClientOptions
        {
            ServerAddresses = fixture.ServerAddress,
            Namespace = string.Empty,
            GrpcPortOffset = 1000,
            DefaultTimeout = 3000
        };

        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await using var config = await NacosGrpcFactory.CreateConfigServiceAsync(anonymous);
            await config.GetConfigAsync("anonymous-probe", "DEFAULT_GROUP", 3000);
        });
    }

    private static async Task<T> WaitAsync<T>(Task<T> task, TimeSpan timeout)
    {
        var completed = await Task.WhenAny(task, Task.Delay(timeout));
        Assert.True(completed == task, $"the expected event did not arrive within {timeout}");
        return await task;
    }
}
