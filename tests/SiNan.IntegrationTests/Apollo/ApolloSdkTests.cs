using System.Net;
using System.Net.Http.Json;
using Com.Ctrip.Framework.Apollo;
using Microsoft.Extensions.Configuration;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Apollo;

/// <summary>
/// Compatibility tests that drive SiNan with the official Apollo .NET client
/// (Com.Ctrip.Framework.Apollo 3.0.0) without any modification. The client talks
/// to the in-memory test server through the handler exposed by the fixture.
/// </summary>
public class ApolloSdkTests(PostgresIdentityFactory factory) : IClassFixture<PostgresIdentityFactory>
{
    private readonly ApolloTestContext _context = new(factory);

    [RequiresPostgresFact]
    public async Task Official_client_loads_configuration_and_follows_publish_and_rollback()
    {
        using var admin = await _context.CreateAdminClientAsync();
        var appId = $"apollo-sdk-{Guid.NewGuid():n}";
        var scopeId = await _context.CreateScopeAsync(admin, appId);

        await ApolloTestContext.PutItemAsync(admin, scopeId, "timeout", "1000");
        await ApolloTestContext.PublishAsync(admin, scopeId);

        using var options = CreateOptions(appId, cacheDir: CreateCacheDirectory());
        var root = BuildConfiguration(options);

        Assert.Equal("1000", root["timeout"]);

        await ApolloTestContext.PutItemAsync(admin, scopeId, "timeout", "2000");
        await ApolloTestContext.PublishAsync(admin, scopeId);

        await WaitForAsync(() => root["timeout"], value => value == "2000", TimeSpan.FromSeconds(30));

        var rollback = await admin.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/rollback",
            new { targetVersion = 1, comment = "sdk rollback" });
        Assert.Equal(System.Net.HttpStatusCode.OK, rollback.StatusCode);

        await WaitForAsync(() => root["timeout"], value => value == "1000", TimeSpan.FromSeconds(30));
    }

    [RequiresPostgresFact]
    public async Task Official_client_discovers_the_config_service_through_the_meta_service()
    {
        using var admin = await _context.CreateAdminClientAsync();
        var appId = $"apollo-meta-{Guid.NewGuid():n}";
        var scopeId = await _context.CreateScopeAsync(admin, appId);

        await ApolloTestContext.PutItemAsync(admin, scopeId, "timeout", "1500");
        await ApolloTestContext.PublishAsync(admin, scopeId);

        using var options = CreateOptions(appId, cacheDir: CreateCacheDirectory());
        options.ConfigServer = null;
        options.MetaServer = "http://localhost";

        var root = BuildConfiguration(options);

        Assert.Equal("1500", root["timeout"]);
    }

    [RequiresPostgresFact]
    public async Task Official_client_receives_gray_releases_for_its_label()
    {
        using var admin = await _context.CreateAdminClientAsync();
        var appId = $"apollo-gray-{Guid.NewGuid():n}";
        var scopeId = await _context.CreateScopeAsync(admin, appId);

        await ApolloTestContext.PutItemAsync(admin, scopeId, "mode", "formal");
        await ApolloTestContext.PublishAsync(admin, scopeId);

        await ApolloTestContext.CreateBranchAsync(admin, scopeId, "gray", appId, [], ["canary"]);
        await ApolloTestContext.PutItemAsync(admin, scopeId, "mode", "gray");
        await ApolloTestContext.PublishAsync(admin, scopeId, branchName: "gray");

        using var canaryOptions = CreateOptions(appId, cacheDir: CreateCacheDirectory());
        canaryOptions.Label = "canary";
        var canaryRoot = BuildConfiguration(canaryOptions);

        using var formalOptions = CreateOptions(appId, cacheDir: CreateCacheDirectory());
        var formalRoot = BuildConfiguration(formalOptions);

        Assert.Equal("gray", canaryRoot["mode"]);
        Assert.Equal("formal", formalRoot["mode"]);
    }

    [RequiresPostgresFact]
    public async Task Official_client_writes_and_reloads_the_local_cache_directory()
    {
        using var admin = await _context.CreateAdminClientAsync();
        var appId = $"apollo-cache-{Guid.NewGuid():n}";
        var scopeId = await _context.CreateScopeAsync(admin, appId);

        await ApolloTestContext.PutItemAsync(admin, scopeId, "cached", "from-server");
        await ApolloTestContext.PublishAsync(admin, scopeId);

        var cacheDir = CreateCacheDirectory();
        using (var options = CreateOptions(appId, cacheDir))
        {
            var root = BuildConfiguration(options);
            Assert.Equal("from-server", root["cached"]);
        }

        // The Apollo .NET client persists each namespace under
        // <LocalCacheDir>/config-cache/... as a properties file.
        var cacheFiles = Directory.GetFiles(cacheDir, "*", SearchOption.AllDirectories);
        Assert.Contains(cacheFiles, path =>
            path.Contains("config-cache", StringComparison.OrdinalIgnoreCase)
            && File.ReadAllText(path).Contains("\"cached\":\"from-server\"", StringComparison.Ordinal));

        // A new client in the same app with no reachable server must still be
        // able to load the published value from the local cache.
        using var offlineOptions = new ApolloOptions
        {
            AppId = appId,
            ConfigServer = ["http://localhost"],
            Namespaces = ["application"],
            LocalCacheDir = cacheDir,
            HttpMessageHandler = new UnavailableHandler(),
            Timeout = 500,
            RefreshInterval = 60_000
        };

        var offlineRoot = BuildConfiguration(offlineOptions);
        Assert.Equal("from-server", offlineRoot["cached"]);
    }

    [RequiresPostgresFact]
    public async Task Official_client_recovers_after_a_server_disconnect()
    {
        using var admin = await _context.CreateAdminClientAsync();
        var appId = $"apollo-reconnect-{Guid.NewGuid():n}";
        var scopeId = await _context.CreateScopeAsync(admin, appId);

        await ApolloTestContext.PutItemAsync(admin, scopeId, "mode", "before");
        await ApolloTestContext.PublishAsync(admin, scopeId);

        using var disconnect = new ToggleableFailureHandler(factory.CreateServerHandler());
        using var options = new ApolloOptions
        {
            AppId = appId,
            ConfigServer = ["http://localhost"],
            Namespaces = ["application"],
            LocalCacheDir = CreateCacheDirectory(),
            HttpMessageHandler = disconnect,
            Timeout = 1000,
            RefreshInterval = 2000
        };

        var root = BuildConfiguration(options);
        Assert.Equal("before", root["mode"]);

        // Simulate the config service becoming unavailable.
        disconnect.Fail = true;
        await ApolloTestContext.PutItemAsync(admin, scopeId, "mode", "after");
        await ApolloTestContext.PublishAsync(admin, scopeId);
        await Task.Delay(TimeSpan.FromSeconds(3));

        // Restore the connection: long polling / periodic refresh must converge.
        disconnect.Fail = false;
        await WaitForAsync(() => root["mode"], value => value == "after", TimeSpan.FromSeconds(45));
    }

    private ApolloOptions CreateOptions(string appId, string cacheDir) => new()
    {
        AppId = appId,
        ConfigServer = ["http://localhost"],
        Namespaces = ["application"],
        LocalCacheDir = cacheDir,
        HttpMessageHandler = factory.CreateServerHandler(),
        Timeout = 5000,
        RefreshInterval = 60_000
    };

    private sealed class UnavailableHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(new HttpRequestException("simulated offline config service"));
    }

    private sealed class ToggleableFailureHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        public volatile bool Fail;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Fail
                ? Task.FromException<HttpResponseMessage>(new HttpRequestException("simulated disconnect", null, HttpStatusCode.ServiceUnavailable))
                : base.SendAsync(request, cancellationToken);
    }

    private static IConfigurationRoot BuildConfiguration(ApolloOptions options)
    {
        var builder = new ConfigurationBuilder();
        builder.AddApollo(options);
        return builder.Build();
    }

    private static string CreateCacheDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"sinan-apollo-sdk-{Guid.NewGuid():n}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static async Task WaitForAsync(Func<string?> read, Func<string?, bool> predicate, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;

        while (DateTimeOffset.UtcNow < deadline)
        {
            if (predicate(read()))
            {
                return;
            }

            await Task.Delay(200);
        }

        Assert.True(predicate(read()), $"the client did not reach the expected value within {timeout}; last value '{read()}'");
    }
}
