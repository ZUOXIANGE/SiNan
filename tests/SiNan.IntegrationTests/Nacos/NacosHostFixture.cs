using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RedNb.Nacos;
using SiNan.WebApi;
using Xunit;

namespace SiNan.IntegrationTests.Nacos;

/// <summary>
/// Starts a real Kestrel host (HTTP for the management and Nacos HTTP API, HTTP/2
/// for the Nacos gRPC API) against an isolated PostgreSQL database. The Nacos
/// client SDK needs real sockets, so the in-memory test server is not enough.
/// </summary>
public sealed class NacosHostFixture : IAsyncLifetime
{
    private WebApplication? _app;
    private string? _databaseName;

    public string BaseUrl { get; private set; } = string.Empty;

    public string ServerAddress { get; private set; } = string.Empty;

    public string GrpcUrl { get; private set; } = string.Empty;

    public bool IsAvailable => _app is not null;

    public async Task InitializeAsync()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("SINAN_TEST_DATABASE");
        if (string.IsNullOrWhiteSpace(adminConnectionString))
        {
            return;
        }

        _databaseName = $"sinan_nacos_{Guid.NewGuid():n}";

        var adminBuilder = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = "postgres" };
        await using (var connection = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        var testBuilder = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = _databaseName };
        var (httpPort, grpcPort) = FindPortPair();

        _app = SiNanWebHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Infrastructure:Database:Enabled"] = "true",
                ["Infrastructure:Database:ConnectionString"] = testBuilder.ConnectionString,
                ["Infrastructure:Database:MigrateOnStartup"] = "true",
                ["Infrastructure:Redis:Enabled"] = "false",
                ["Infrastructure:Outbox:Enabled"] = "false",
                ["Jwt:Issuer"] = "sinan-tests",
                ["Jwt:Audience"] = "sinan-tests",
                ["Jwt:SigningKey"] = "integration-tests-signing-key-0123456789abcdef",
                ["Nacos:ContextPath"] = "nacos",
                ["Nacos:AuthEnabled"] = "true",
                ["Registry:EphemeralInstanceTtlSeconds"] = "60",
                ["Observability:OtlpEndpoint"] = string.Empty
            }),
            builder => builder.Services.Configure<KestrelServerOptions>(kestrel =>
            {
                kestrel.ListenLocalhost(httpPort, options => options.Protocols = HttpProtocols.Http1AndHttp2);
                kestrel.ListenLocalhost(grpcPort, options => options.Protocols = HttpProtocols.Http2);
            }));

        await _app.StartAsync();

        BaseUrl = $"http://127.0.0.1:{httpPort}";
        ServerAddress = $"127.0.0.1:{httpPort}";
        GrpcUrl = $"http://127.0.0.1:{grpcPort}";
    }

    public NacosClientOptions CreateOptions() => new()
    {
        ServerAddresses = ServerAddress,
        Namespace = string.Empty,
        Username = "nacos",
        Password = "nacos",
        GrpcPortOffset = 1000,
        DefaultTimeout = 5000,
        LongPollTimeout = 30000
    };

    /// <summary>Creates the first administrator through the Nacos bootstrap endpoint.</summary>
    public async Task EnsureAdminAsync()
    {
        using var client = new HttpClient { BaseAddress = new Uri(BaseUrl) };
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
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }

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

        throw new InvalidOperationException("Could not find a free port pair for the Nacos host.");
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
