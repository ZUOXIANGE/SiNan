using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Security;

/// <summary>
/// The quotas of risks R10 and R11: authentication is limited per client
/// address, long lived streams are capped, and the management plane stays
/// unlimited so that operators are never locked out by client traffic.
/// </summary>
public class RateLimitingTests
{
    private static WebApplicationFactory<Program> CreateFactory(params (string Key, string Value)[] settings)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Infrastructure:Database:Enabled", "false");
            builder.UseSetting("Infrastructure:Database:MigrateOnStartup", "false");
            builder.UseSetting("Infrastructure:Redis:Enabled", "false");
            builder.UseSetting("Infrastructure:Outbox:Enabled", "false");
            builder.UseSetting("Jwt:Issuer", "sinan-tests");
            builder.UseSetting("Jwt:Audience", "sinan-tests");
            builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-0123456789abcdef");
            builder.UseSetting("RateLimiting:Enabled", "true");

            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }
        });

        return factory;
    }

    [Fact]
    public async Task Authentication_attempts_are_limited_per_client_address()
    {
        using var factory = CreateFactory(
            ("RateLimiting:AuthPermitLimit", "2"),
            ("RateLimiting:AuthWindowSeconds", "60"));

        using var client = factory.CreateClient();

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var allowed = await client.PostAsJsonAsync(
                "/api/v1/auth/login",
                new { username = "root", password = "wrong" });

            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }

        var limited = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { username = "root", password = "wrong" });

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task Management_requests_are_not_limited()
    {
        using var factory = CreateFactory(("RateLimiting:AuthPermitLimit", "1"));
        using var client = factory.CreateClient();

        for (var attempt = 0; attempt < 25; attempt++)
        {
            var response = await client.GetAsync("/api/v1/platform/info");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    /// <summary>
    /// A long poll only holds its permit while the request is in flight, so this
    /// test needs a real PostgreSQL; without it the endpoint answers immediately
    /// and the permit is released before the second request arrives.
    /// </summary>
    [RequiresPostgresFact]
    public async Task A_long_poll_that_exceeds_the_concurrency_limit_is_rejected()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("SINAN_TEST_DATABASE")!;
        var databaseName = $"sinan_ratelimit_{Guid.NewGuid():n}";

        var adminBuilder = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = "postgres" };
        await using (var connection = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        var testBuilder = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = databaseName };

        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseSetting("Infrastructure:Database:Enabled", "true");
                builder.UseSetting("Infrastructure:Database:ConnectionString", testBuilder.ConnectionString);
                builder.UseSetting("Infrastructure:Database:MigrateOnStartup", "true");
                builder.UseSetting("Infrastructure:Redis:Enabled", "false");
                builder.UseSetting("Infrastructure:Outbox:Enabled", "false");
                builder.UseSetting("Jwt:Issuer", "sinan-tests");
                builder.UseSetting("Jwt:Audience", "sinan-tests");
                builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-0123456789abcdef");
                builder.UseSetting("Apollo:LongPollingTimeoutSeconds", "30");
                builder.UseSetting("RateLimiting:Enabled", "true");
                builder.UseSetting("RateLimiting:ConcurrencyLimit", "1");
            });

            using var client = factory.CreateClient();

            var notifications = Uri.EscapeDataString(
                "[{\"namespaceName\":\"application\",\"notificationId\":-1}]");

            using var cancellation = new CancellationTokenSource();

            var first = client.GetAsync(
                $"/notifications/v2?appId=rate-limit&cluster=default&notifications={notifications}",
                cancellation.Token);

            // The poll must be waiting before the second request arrives.
            await Task.Delay(TimeSpan.FromSeconds(2));

            var second = await client.GetAsync(
                $"/notifications/v2?appId=rate-limit&cluster=default&notifications={notifications}");

            Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);

            // The first poll is still waiting; cancel it instead of disposing a
            // task that has not completed.
            await cancellation.CancelAsync();

            try
            {
                await first;
            }
            catch (OperationCanceledException)
            {
            }
        }
        finally
        {
            await using var connection = new NpgsqlConnection(adminBuilder.ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)", connection);
            await command.ExecuteNonQueryAsync();
        }
    }
}
