using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RedNb.Nacos;
using RedNb.Nacos.Config;
using RedNb.Nacos.Grpc;
using RedNb.Nacos.Http;
using RedNb.Nacos.Naming;
using SiNan.IntegrationTests.Identity;
using SiNan.WebApi;
using Xunit;

namespace SiNan.IntegrationTests.Nacos;

/// <summary>
/// A controllable host for SDK resilience scenarios: it can be stopped and
/// restarted on the same ports against the same database so that the real
/// RedNb.Nacos client has to reconnect.
/// </summary>
public sealed class NacosSdkRecoveryFixture : IAsyncLifetime
{
    private WebApplication? _app;
    private string? _databaseName;

    public string DatabaseConnectionString { get; private set; } = string.Empty;
    public string ServerAddress => $"127.0.0.1:{HttpPort}";
    public bool IsAvailable { get; private set; }
    public string? UnavailableReason { get; private set; }
    public int HttpPort { get; private set; }
    public int GrpcPort { get; private set; }

    public async Task InitializeAsync()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("SINAN_TEST_DATABASE");
        if (string.IsNullOrWhiteSpace(adminConnectionString))
        {
            UnavailableReason = "SINAN_TEST_DATABASE is not set.";
            return;
        }

        _databaseName = $"sinan_nacos_recovery_{Guid.NewGuid():n}";

        var adminBuilder = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = "postgres" };
        await using (var connection = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        DatabaseConnectionString = new NpgsqlConnectionStringBuilder(adminConnectionString)
        {
            Database = _databaseName
        }.ConnectionString;

        (HttpPort, GrpcPort) = FindPortPair();
        await StartAsync(migrate: true);
        await EnsureAdminAsync();
        IsAvailable = true;
    }

    public async Task StartAsync(bool migrate)
    {
        _app = SiNanWebHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Infrastructure:Database:Enabled"] = "true",
                ["Infrastructure:Database:ConnectionString"] = DatabaseConnectionString,
                ["Infrastructure:Database:MigrateOnStartup"] = migrate ? "true" : "false",
                ["Infrastructure:Redis:Enabled"] = "false",
                ["Infrastructure:Outbox:Enabled"] = "false",
                ["Jwt:Issuer"] = "sinan-tests",
                ["Jwt:Audience"] = "sinan-tests",
                ["Jwt:SigningKey"] = "integration-tests-signing-key-0123456789abcdef",
                ["Nacos:ContextPath"] = "nacos",
                ["Nacos:AuthEnabled"] = "true",
                ["Registry:EphemeralInstanceTtlSeconds"] = "6",
                ["Registry:ExpiryScanIntervalSeconds"] = "1",
                ["Observability:OtlpEndpoint"] = string.Empty
            }),
            builder => builder.Services.Configure<KestrelServerOptions>(kestrel =>
            {
                kestrel.ListenLocalhost(HttpPort, options => options.Protocols = HttpProtocols.Http1AndHttp2);
                kestrel.ListenLocalhost(GrpcPort, options => options.Protocols = HttpProtocols.Http2);
            }));

        await _app.StartAsync();
    }

    public async Task StopAsync()
    {
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
            _app = null;
        }
    }

    public NacosClientOptions CreateOptions() => new()
    {
        ServerAddresses = ServerAddress,
        Namespace = string.Empty,
        Username = "nacos",
        Password = "nacos",
        GrpcPortOffset = GrpcPort - HttpPort,
        DefaultTimeout = 5000,
        LongPollTimeout = 10000
    };

    public async Task EnsureAdminAsync()
    {
        using var client = new HttpClient { BaseAddress = new Uri($"http://{ServerAddress}") };
        var response = await client.PostAsync(
            "/nacos/v3/auth/user/admin",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["password"] = "nacos" }));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            body.Contains("\"code\":0", StringComparison.Ordinal) || body.Contains("\"code\":409", StringComparison.Ordinal),
            $"unexpected bootstrap response: {body}");
    }

    public async Task DisposeAsync()
    {
        await StopAsync();

        var adminConnectionString = Environment.GetEnvironmentVariable("SINAN_TEST_DATABASE");
        if (string.IsNullOrWhiteSpace(adminConnectionString) || _databaseName is null)
        {
            return;
        }

        var adminBuilder = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = "postgres" };
        await using var connection = new NpgsqlConnection(adminBuilder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }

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

        throw new InvalidOperationException("Could not find a free port pair for the Nacos recovery host.");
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

/// <summary>
/// Covers the 12.4 Nacos SDK requirements that go beyond the happy path:
/// heartbeat, reconnect, concurrent operations and exception recovery.
/// </summary>
public class NacosSdkRecoveryTests(NacosSdkRecoveryFixture fixture) : IClassFixture<NacosSdkRecoveryFixture>
{
    private sealed class CallbackListener(Action<ConfigInfo> callback) : IConfigChangeListener
    {
        public void OnReceiveConfigInfo(ConfigInfo configInfo) => callback(configInfo);
    }

    [RequiresPostgresFact]
    public async Task Sdk_heartbeats_keep_an_ephemeral_instance_alive_past_its_ttl()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        var options = fixture.CreateOptions();
        // The HTTP naming SDK runs a BeatReactor for the instances it registers,
        // which is the SDK path for the 12.4 "Instance Heartbeat" requirement.
        await using var naming = new NacosFactory().CreateNamingService(options);
        await using var observer = await NacosGrpcFactory.CreateNamingServiceAsync(options);

        var serviceName = $"beat-{Guid.NewGuid():n}";
        var instance = new Instance
        {
            Ip = "127.0.0.1",
            Port = 19001,
            Weight = 1.0,
            Healthy = true,
            Enabled = true,
            Ephemeral = true,
            ClusterName = "DEFAULT",
            Metadata = new Dictionary<string, string>
            {
                ["preserved.heart.beat.interval"] = "1000"
            }
        };

        await naming.RegisterInstanceAsync(serviceName, "DEFAULT_GROUP", instance);
        var initial = await observer.GetAllInstancesAsync(serviceName, "DEFAULT_GROUP", false);
        Assert.Contains(initial, item => item.Port == 19001 && item.Healthy);

        // The server TTL is 6s. With one-second SDK heartbeats the instance must
        // still be healthy after two TTLs; without heartbeats it would expire.
        await Task.Delay(TimeSpan.FromSeconds(14));

        var instances = await observer.GetAllInstancesAsync(serviceName, "DEFAULT_GROUP", false);
        Assert.Contains(instances, item => item.Port == 19001 && item.Healthy);
    }

    [RequiresPostgresFact]
    public async Task Sdk_reconnects_after_a_server_restart_and_resumes_push()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        var options = fixture.CreateOptions();
        await using var publisher = await NacosGrpcFactory.CreateConfigServiceAsync(options);
        await using var subscriber = await NacosGrpcFactory.CreateConfigServiceAsync(options);

        var dataId = $"reconnect-{Guid.NewGuid():n}.yaml";
        Assert.True(await publisher.PublishConfigAsync(dataId, "DEFAULT_GROUP", "version: 1\n", "yaml"));
        Assert.Contains("version: 1", await subscriber.GetConfigAsync(dataId, "DEFAULT_GROUP", 5000));

        var pushed = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await subscriber.AddListenerAsync(
            dataId,
            "DEFAULT_GROUP",
            new CallbackListener(info => pushed.TrySetResult(info.Content)));
        await Task.Delay(500);

        await fixture.StopAsync();
        await Task.Delay(TimeSpan.FromSeconds(2));
        await fixture.StartAsync(migrate: false);
        await fixture.EnsureAdminAsync();

        // Give the SDK time to re-establish its gRPC stream and re-subscribe.
        await WaitUntilAsync(async () =>
        {
            try
            {
                return await publisher.PublishConfigAsync(dataId, "DEFAULT_GROUP", "version: 2\n", "yaml");
            }
            catch
            {
                return false;
            }
        }, TimeSpan.FromSeconds(45));

        var completed = await Task.WhenAny(pushed.Task, Task.Delay(TimeSpan.FromSeconds(60)));
        Assert.True(completed == pushed.Task, "the SDK listener did not resume after the server restarted");
        Assert.Contains("version: 2", await pushed.Task);
    }

    [RequiresPostgresFact]
    public async Task Concurrent_publish_and_register_operations_all_succeed()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        var options = fixture.CreateOptions();
        await using var config = await NacosGrpcFactory.CreateConfigServiceAsync(options);
        await using var naming = await NacosGrpcFactory.CreateNamingServiceAsync(options);

        var run = Guid.NewGuid().ToString("n");
        var tasks = Enumerable.Range(0, 12).Select(index => Task.Run(async () =>
        {
            var dataId = $"concurrent-{run}-{index}.yaml";
            var serviceName = $"concurrent-{run}-{index}";
            var content = $"index: {index}\n";

            Assert.True(await config.PublishConfigAsync(dataId, "DEFAULT_GROUP", content, "yaml"));
            await naming.RegisterInstanceAsync(serviceName, "DEFAULT_GROUP", "127.0.0.1", 19100 + index);

            return (dataId, serviceName, content, port: 19100 + index);
        })).ToArray();

        var created = await Task.WhenAll(tasks);

        foreach (var item in created)
        {
            Assert.Equal(item.content, await config.GetConfigAsync(item.dataId, "DEFAULT_GROUP", 5000));
            var instances = await naming.GetAllInstancesAsync(item.serviceName, "DEFAULT_GROUP", false);
            Assert.Contains(instances, instance => instance.Port == item.port && instance.Healthy);
        }
    }

    [RequiresPostgresFact]
    public async Task Invalid_operations_do_not_break_the_sdk_connection()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        var options = fixture.CreateOptions();
        await using var config = await NacosGrpcFactory.CreateConfigServiceAsync(options);
        await using var naming = await NacosGrpcFactory.CreateNamingServiceAsync(options);

        Assert.Null(await config.GetConfigAsync($"missing-{Guid.NewGuid():n}", "DEFAULT_GROUP", 5000));
        await Assert.ThrowsAnyAsync<Exception>(async () =>
            await naming.DeregisterInstanceAsync($"unknown-{Guid.NewGuid():n}", "DEFAULT_GROUP", "127.0.0.1", 19200));

        // The same connections must still serve valid operations.
        var dataId = $"recovered-{Guid.NewGuid():n}.yaml";
        var serviceName = $"recovered-{Guid.NewGuid():n}";
        Assert.True(await config.PublishConfigAsync(dataId, "DEFAULT_GROUP", "ok: true\n", "yaml"));
        Assert.Contains("ok: true", await config.GetConfigAsync(dataId, "DEFAULT_GROUP", 5000));
        await naming.RegisterInstanceAsync(serviceName, "DEFAULT_GROUP", "127.0.0.1", 19201);
        Assert.Contains(
            await naming.GetAllInstancesAsync(serviceName, "DEFAULT_GROUP", false),
            instance => instance.Port == 19201);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> predicate, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await predicate())
            {
                return;
            }

            await Task.Delay(500);
        }

        Assert.Fail($"the condition did not hold within {timeout}");
    }
}
