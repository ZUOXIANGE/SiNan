using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Testcontainers.Redis;
using Xunit;

namespace SiNan.IntegrationTests.Containers;

/// <summary>
/// Starts a Redis container and an isolated PostgreSQL database, then hands out
/// host instances that share both. Two nodes built from this fixture behave like
/// two replicas of a real deployment: shared state plus the Redis event channel,
/// with distinct node identities so that each ignores its own events.
/// </summary>
public sealed class SharedStateFixture : IAsyncLifetime
{
    private readonly List<WebApplicationFactory<Program>> _nodes = [];
    private RedisContainer? _redis;
    private string? _databaseName;

    public string RedisConnectionString { get; private set; } = string.Empty;

    public string DatabaseConnectionString { get; private set; } = string.Empty;

    public bool IsAvailable { get; private set; }

    public string? UnavailableReason { get; private set; }

    public async Task InitializeAsync()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("SINAN_TEST_DATABASE");

        if (string.IsNullOrWhiteSpace(adminConnectionString))
        {
            UnavailableReason = "SINAN_TEST_DATABASE is not set.";
            return;
        }

        try
        {
            _redis = new RedisBuilder("redis:8.12.2").Build();
            await _redis.StartAsync();
            RedisConnectionString = _redis.GetConnectionString();
        }
        catch (Exception exception)
        {
            UnavailableReason = $"Docker is not usable for Testcontainers: {exception.Message}";
            return;
        }

        _databaseName = $"sinan_shared_{Guid.NewGuid():n}";

        var adminBuilder = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = "postgres" };
        await using (var connection = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        var testBuilder = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = _databaseName };
        DatabaseConnectionString = testBuilder.ConnectionString;

        // Apply the schema once through a throwaway host so that the nodes under
        // test never race each other on migrations.
        using (var migrator = CreateNode("migrator", migrate: true))
        using (var client = migrator.CreateClient())
        {
            var ready = await client.GetAsync("/health/ready");
            ready.EnsureSuccessStatusCode();
        }

        IsAvailable = true;
    }

    /// <summary>Creates a node that shares the fixture state with a distinct node identity.</summary>
    public WebApplicationFactory<Program> CreateNode(
        string nodeId,
        bool migrate = false,
        Action<IWebHostBuilder>? configure = null)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Node:Id", nodeId);
            builder.UseSetting("Infrastructure:Database:Enabled", "true");
            builder.UseSetting("Infrastructure:Database:ConnectionString", DatabaseConnectionString);
            builder.UseSetting("Infrastructure:Database:MigrateOnStartup", migrate ? "true" : "false");
            builder.UseSetting("Infrastructure:Redis:Enabled", "true");
            builder.UseSetting("Infrastructure:Redis:ConnectionString", RedisConnectionString);
            builder.UseSetting("Infrastructure:Outbox:Enabled", "true");
            builder.UseSetting("Infrastructure:Outbox:PollInterval", "00:00:00.20");
            builder.UseSetting("Jwt:Issuer", "sinan-tests");
            builder.UseSetting("Jwt:Audience", "sinan-tests");
            builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-0123456789abcdef");
            builder.UseSetting("Apollo:DefaultEnvironment", "DEV");
            builder.UseSetting("Apollo:LongPollingTimeoutSeconds", "30");
            builder.UseSetting("Registry:EphemeralInstanceTtlSeconds", "30");
            builder.UseSetting("Registry:ExpiryScanIntervalSeconds", "1");
            configure?.Invoke(builder);
        });

        _nodes.Add(factory);
        return factory;
    }

    public async Task DisposeAsync()
    {
        foreach (var node in _nodes)
        {
            node.Dispose();
        }

        _nodes.Clear();

        if (_redis is not null)
        {
            await _redis.DisposeAsync();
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
}
