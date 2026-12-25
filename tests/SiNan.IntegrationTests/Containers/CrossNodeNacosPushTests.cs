using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RedNb.Nacos;
using RedNb.Nacos.Config;
using RedNb.Nacos.Grpc;
using SiNan.Application.Abstractions;
using SiNan.WebApi;
using Xunit;

namespace SiNan.IntegrationTests.Containers;

/// <summary>
/// Two real Kestrel hosts that share PostgreSQL and Redis: a configuration
/// published on one node must reach a Nacos client that listens on the other,
/// which is the cross node push path of the gRPC adapter.
/// </summary>
public class CrossNodeNacosPushTests(SharedStateFixture fixture) : IClassFixture<SharedStateFixture>
{
    private sealed class CallbackListener(Action<ConfigInfo> callback) : IConfigChangeListener
    {
        public void OnReceiveConfigInfo(ConfigInfo configInfo) => callback(configInfo);
    }

    [RequiresContainersFact]
    public async Task A_publish_on_one_node_pushes_to_a_nacos_listener_on_another()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        var (httpA, grpcA) = FindPortPair();
        var (httpB, grpcB) = FindPortPair();

        await using var nodeA = BuildNode(httpA, grpcA, "nacos-node-a");
        await using var nodeB = BuildNode(httpB, grpcB, "nacos-node-b");

        await nodeA.StartAsync();
        await nodeB.StartAsync();

        try
        {
            await EnsureNacosAdministratorAsync(httpA);

            var dataId = $"cross-{Guid.NewGuid():n}.yaml";
            var publisher = await NacosGrpcFactory.CreateConfigServiceAsync(Options(httpA));
            var subscriber = await NacosGrpcFactory.CreateConfigServiceAsync(Options(httpB));

            await using (publisher)
            await using (subscriber)
            {
                Assert.True(await publisher.PublishConfigAsync(dataId, "DEFAULT_GROUP", "server:\n  port: 8080\n", "yaml"));

                var received = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
                await subscriber.AddListenerAsync(
                    dataId,
                    "DEFAULT_GROUP",
                    new CallbackListener(info => received.TrySetResult(info.Content)));

                // Let the listener register on node B and both nodes join the channel.
                await Task.Delay(TimeSpan.FromSeconds(2));

                Assert.True(await publisher.PublishConfigAsync(dataId, "DEFAULT_GROUP", "server:\n  port: 9090\n", "yaml"));

                var finished = await Task.WhenAny(received.Task, Task.Delay(TimeSpan.FromSeconds(40)));
                Assert.True(finished == received.Task, "the listener on the other node never received the push");

                var content = await received.Task;
                Assert.Contains("port: 9090", content);
            }
        }
        finally
        {
            await nodeA.StopAsync();
            await nodeB.StopAsync();
        }
    }

    [RequiresContainersFact]
    public async Task Full_resync_pushes_current_state_to_active_listeners_after_a_channel_reconnect()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        var (httpA, grpcA) = FindPortPair();
        var (httpB, grpcB) = FindPortPair();

        await using var nodeA = BuildNode(httpA, grpcA, "resync-node-a");
        await using var nodeB = BuildNode(httpB, grpcB, "resync-node-b");

        await nodeA.StartAsync();
        await nodeB.StartAsync();

        try
        {
            await EnsureNacosAdministratorAsync(httpA);

            var dataId = $"resync-{Guid.NewGuid():n}.yaml";
            var publisher = await NacosGrpcFactory.CreateConfigServiceAsync(Options(httpA));
            var subscriber = await NacosGrpcFactory.CreateConfigServiceAsync(Options(httpB));

            await using (publisher)
            await using (subscriber)
            {
                Assert.True(await publisher.PublishConfigAsync(dataId, "DEFAULT_GROUP", "version: 1\n", "yaml"));

                var received = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
                await subscriber.AddListenerAsync(
                    dataId,
                    "DEFAULT_GROUP",
                    new CallbackListener(info => received.TrySetResult(info.Content)));

                await Task.Delay(TimeSpan.FromSeconds(2));
                Assert.False(received.Task.IsCompleted, "no push should happen before the resync signal");

                long resyncs = 0;
                long pushes = 0;
                using var listener = new System.Diagnostics.Metrics.MeterListener();
                listener.SetMeasurementEventCallback<long>((instrument, measurement, _, _) =>
                {
                    if (instrument == SiNan.Shared.Diagnostics.SiNanMetrics.FullResyncCount)
                    {
                        Interlocked.Add(ref resyncs, measurement);
                    }
                });
                listener.SetMeasurementEventCallback<double>((instrument, _, _, _) =>
                {
                    if (instrument == SiNan.Shared.Diagnostics.SiNanMetrics.PushLatencyMilliseconds)
                    {
                        Interlocked.Increment(ref pushes);
                    }
                });
                listener.EnableMeasurementEvents(SiNan.Shared.Diagnostics.SiNanMetrics.FullResyncCount);
                listener.EnableMeasurementEvents(SiNan.Shared.Diagnostics.SiNanMetrics.PushLatencyMilliseconds);
                listener.Start();

                // Simulate the Redis event channel reconnecting after missed events.
                nodeB.Services.GetRequiredService<IFullResyncSignal>().Request();

                var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(20);
                while (DateTimeOffset.UtcNow < deadline && (resyncs == 0 || pushes == 0))
                {
                    await Task.Delay(100);
                }

                Assert.True(resyncs > 0, "full resync did not run");
                Assert.True(pushes > 0, "full resync did not push current state to the active listener");
                // The SDK deduplicates pushes whose MD5 matches its local cache,
                // so unchanged content is intentionally not raised to callbacks.
                Assert.Equal("version: 1\n", await subscriber.GetConfigAsync(dataId, "DEFAULT_GROUP", 5000));
            }
        }
        finally
        {
            await nodeA.StopAsync();
            await nodeB.StopAsync();
        }
    }

    private static NacosClientOptions Options(int httpPort) => new()
    {
        ServerAddresses = $"127.0.0.1:{httpPort}",
        Namespace = string.Empty,
        Username = "nacos",
        Password = "nacos",
        GrpcPortOffset = 1000,
        DefaultTimeout = 5000,
        LongPollTimeout = 30000
    };

    private static async Task EnsureNacosAdministratorAsync(int httpPort)
    {
        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{httpPort}") };
        var response = await client.PostAsync(
            "/nacos/v3/auth/user/admin",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["password"] = "nacos" }));

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            body.Contains("\"code\":0", StringComparison.Ordinal) || body.Contains("\"code\":409", StringComparison.Ordinal),
            $"unexpected bootstrap response: {body}");
    }

    private WebApplication BuildNode(int httpPort, int grpcPort, string nodeId) =>
        SiNanWebHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Node:Id"] = nodeId,
                ["Infrastructure:Database:Enabled"] = "true",
                ["Infrastructure:Database:ConnectionString"] = fixture.DatabaseConnectionString,
                ["Infrastructure:Database:MigrateOnStartup"] = "false",
                ["Infrastructure:Redis:Enabled"] = "true",
                ["Infrastructure:Redis:ConnectionString"] = fixture.RedisConnectionString,
                ["Infrastructure:Outbox:Enabled"] = "true",
                ["Infrastructure:Outbox:PollInterval"] = "00:00:00.20",
                ["Jwt:Issuer"] = "sinan-tests",
                ["Jwt:Audience"] = "sinan-tests",
                ["Jwt:SigningKey"] = "integration-tests-signing-key-0123456789abcdef",
                ["Nacos:ContextPath"] = "nacos",
                ["Nacos:AuthEnabled"] = "true",
                ["Registry:EphemeralInstanceTtlSeconds"] = "30",
                ["Observability:OtlpEndpoint"] = string.Empty
            }),
            builder => builder.Services.Configure<KestrelServerOptions>(kestrel =>
            {
                kestrel.ListenLocalhost(httpPort, options => options.Protocols = HttpProtocols.Http1AndHttp2);
                kestrel.ListenLocalhost(grpcPort, options => options.Protocols = HttpProtocols.Http2);
            }));

    private static (int Http, int Grpc) FindPortPair()
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var http = GetFreePort();
            var grpc = http + 1000;

            if (IsFree(grpc))
            {
                return (http, grpc);
            }
        }

        throw new InvalidOperationException("Could not find a free port pair for the Nacos nodes.");
    }

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static bool IsFree(int port)
    {
        try
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
