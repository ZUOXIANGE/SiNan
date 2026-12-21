using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Xunit;

namespace SiNan.IntegrationTests.Identity;

/// <summary>
/// Creates an isolated PostgreSQL database per test class, applies the migrations
/// through the host and drops the database afterwards.
/// </summary>
public sealed class PostgresIdentityFactory : IAsyncLifetime
{
    private WebApplicationFactory<Program>? _factory;
    private string? _databaseName;

    public async Task InitializeAsync()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("SINAN_TEST_DATABASE");
        if (string.IsNullOrWhiteSpace(adminConnectionString))
        {
            return;
        }

        _databaseName = $"sinan_test_{Guid.NewGuid():n}";

        var adminBuilder = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = "postgres" };
        await using (var connection = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        var testBuilder = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = _databaseName };

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Infrastructure:Database:Enabled", "true");
            builder.UseSetting("Infrastructure:Database:ConnectionString", testBuilder.ConnectionString);
            builder.UseSetting("Infrastructure:Database:MigrateOnStartup", "true");
            builder.UseSetting("Infrastructure:Redis:Enabled", "false");
            builder.UseSetting("Infrastructure:Outbox:Enabled", "false");
            builder.UseSetting("Jwt:Issuer", "sinan-tests");
            builder.UseSetting("Jwt:Audience", "sinan-tests");
            builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-0123456789abcdef");
            builder.UseSetting("Apollo:DefaultEnvironment", "DEV");
            builder.UseSetting("Apollo:LongPollingTimeoutSeconds", "1");
            builder.UseSetting("Registry:EphemeralInstanceTtlSeconds", "2");
            builder.UseSetting("Registry:ExpiryScanIntervalSeconds", "1");
            builder.UseSetting("Registry:HealthCheckIntervalSeconds", "1");
            builder.UseSetting("Registry:HealthCheckTimeoutMilliseconds", "300");
        });
    }

    public HttpClient CreateClient() =>
        _factory?.CreateClient() ?? throw new InvalidOperationException("PostgreSQL is not configured for tests.");

    public IServiceProvider Services =>
        _factory?.Services ?? throw new InvalidOperationException("PostgreSQL is not configured for tests.");

    /// <summary>
    /// Handler that routes real HTTP requests into the in-memory test server. The
    /// official Apollo SDK uses it through <c>ApolloOptions.HttpMessageHandler</c>.
    /// </summary>
    public HttpMessageHandler CreateServerHandler() =>
        _factory?.Server.CreateHandler() ?? throw new InvalidOperationException("PostgreSQL is not configured for tests.");

    public async Task DisposeAsync()
    {
        _factory?.Dispose();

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
