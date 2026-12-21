using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Apollo;

public class ApolloProtocolTests(PostgresIdentityFactory factory) : IClassFixture<PostgresIdentityFactory>
{
    private readonly ApolloTestContext _context = new(factory);

    [RequiresPostgresFact]
    public async Task Meta_service_returns_instances_for_the_environment()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/services/config?appId=orders&ip=127.0.0.1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var instances = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(instances.GetArrayLength() > 0);

        var homepage = instances[0].GetProperty("homepageUrl").GetString();
        Assert.Contains("/apollo/DEV", homepage);
        Assert.False(string.IsNullOrWhiteSpace(instances[0].GetProperty("instanceId").GetString()));
    }

    [RequiresPostgresFact]
    public async Task Config_endpoint_serves_releases_and_reports_not_modified()
    {
        using var admin = await _context.CreateAdminClientAsync();
        var appId = $"apollo-{Guid.NewGuid():n}";
        var scopeId = await _context.CreateScopeAsync(admin, appId);

        await ApolloTestContext.PutItemAsync(admin, scopeId, "timeout", "1000");
        await ApolloTestContext.PublishAsync(admin, scopeId);

        using var client = factory.CreateClient();

        var config = await client.GetFromJsonAsync<JsonElement>($"/configs/{appId}/default/application");
        Assert.Equal(appId, config.GetProperty("appId").GetString());
        Assert.Equal("1000", config.GetProperty("configurations").GetProperty("timeout").GetString());

        var releaseKey = config.GetProperty("releaseKey").GetString();
        Assert.False(string.IsNullOrWhiteSpace(releaseKey));

        var notModified = await client.GetAsync($"/configs/{appId}/default/application?releaseKey={Uri.EscapeDataString(releaseKey!)}");
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
        Assert.Equal(0, notModified.Content.Headers.ContentLength ?? 0);

        var missing = await client.GetAsync($"/configs/{appId}/default/unknown-namespace");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Notifications_endpoint_validates_input_and_reports_changes()
    {
        using var admin = await _context.CreateAdminClientAsync();
        var appId = $"apollo-{Guid.NewGuid():n}";
        var scopeId = await _context.CreateScopeAsync(admin, appId);
        await ApolloTestContext.PutItemAsync(admin, scopeId, "timeout", "1000");
        var firstRelease = await ApolloTestContext.PublishAsync(admin, scopeId);
        var firstVersion = firstRelease.GetProperty("version").GetInt64();

        using var client = factory.CreateClient();

        var missingParameters = await client.GetAsync($"/notifications/v2?appId={appId}");
        Assert.Equal(HttpStatusCode.BadRequest, missingParameters.StatusCode);

        var invalidJson = await client.GetAsync(
            $"/notifications/v2?appId={appId}&cluster=default&notifications=not-json");
        Assert.Equal(HttpStatusCode.BadRequest, invalidJson.StatusCode);

        var initial = await client.GetFromJsonAsync<JsonElement>(
            $"/notifications/v2?appId={appId}&cluster=default&notifications={Uri.EscapeDataString("[{\"namespaceName\":\"application\",\"notificationId\":-1}]")}");

        Assert.Equal(1, initial.GetArrayLength());
        Assert.Equal(firstVersion, initial[0].GetProperty("notificationId").GetInt64());
        Assert.True(initial[0].GetProperty("messages").GetProperty("details").EnumerateObject().Any());

        var unchanged = await client.GetAsync(
            $"/notifications/v2?appId={appId}&cluster=default&notifications={Uri.EscapeDataString($"[{{\"namespaceName\":\"application\",\"notificationId\":{firstVersion}}}]")}");
        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);

        await ApolloTestContext.PutItemAsync(admin, scopeId, "timeout", "2000");
        var secondRelease = await ApolloTestContext.PublishAsync(admin, scopeId);
        var secondVersion = secondRelease.GetProperty("version").GetInt64();

        var changed = await client.GetFromJsonAsync<JsonElement>(
            $"/notifications/v2?appId={appId}&cluster=default&notifications={Uri.EscapeDataString($"[{{\"namespaceName\":\"application\",\"notificationId\":{firstVersion}}}]")}");

        Assert.Equal(secondVersion, changed[0].GetProperty("notificationId").GetInt64());
    }

    [RequiresPostgresFact]
    public async Task Cluster_fallback_and_public_namespaces_are_resolved()
    {
        using var admin = await _context.CreateAdminClientAsync();
        var appId = $"apollo-{Guid.NewGuid():n}";
        var scopeId = await _context.CreateScopeAsync(admin, appId);
        await ApolloTestContext.PutItemAsync(admin, scopeId, "timeout", "1000");
        await ApolloTestContext.PublishAsync(admin, scopeId);

        var publicOwner = $"owner-{Guid.NewGuid():n}";
        var publicScopeId = await _context.CreateScopeAsync(admin, publicOwner, namespaceName: "shared", isPublic: true);
        await ApolloTestContext.PutItemAsync(admin, publicScopeId, "shared-key", "shared-value");
        await ApolloTestContext.PublishAsync(admin, publicScopeId);

        using var client = factory.CreateClient();

        // Unknown cluster falls back to the default cluster.
        var fallback = await client.GetFromJsonAsync<JsonElement>($"/configs/{appId}/shanghai/application");
        Assert.Equal("1000", fallback.GetProperty("configurations").GetProperty("timeout").GetString());

        // A namespace that the application does not own resolves to the public namespace.
        var consumer = $"consumer-{Guid.NewGuid():n}";
        var publicConfig = await client.GetFromJsonAsync<JsonElement>($"/configs/{consumer}/default/shared");
        Assert.Equal("shared-value", publicConfig.GetProperty("configurations").GetProperty("shared-key").GetString());
    }

    [RequiresPostgresFact]
    public async Task Gray_release_is_served_to_matching_clients_only()
    {
        using var admin = await _context.CreateAdminClientAsync();
        var appId = $"apollo-{Guid.NewGuid():n}";
        var scopeId = await _context.CreateScopeAsync(admin, appId);

        await ApolloTestContext.PutItemAsync(admin, scopeId, "mode", "formal");
        await ApolloTestContext.PublishAsync(admin, scopeId);

        await ApolloTestContext.CreateBranchAsync(admin, scopeId, "gray", appId, [], ["canary"]);
        await ApolloTestContext.PutItemAsync(admin, scopeId, "mode", "gray");
        await ApolloTestContext.PublishAsync(admin, scopeId, branchName: "gray");

        using var client = factory.CreateClient();

        var formal = await client.GetFromJsonAsync<JsonElement>($"/configs/{appId}/default/application");
        Assert.Equal("formal", formal.GetProperty("configurations").GetProperty("mode").GetString());

        var canary = await client.GetFromJsonAsync<JsonElement>($"/configs/{appId}/default/application?label=canary");
        Assert.Equal("gray", canary.GetProperty("configurations").GetProperty("mode").GetString());

        var abandon = await admin.DeleteAsync($"/api/v1/config/scopes/{scopeId}/branches/gray");
        Assert.Equal(HttpStatusCode.NoContent, abandon.StatusCode);

        var afterAbandon = await client.GetFromJsonAsync<JsonElement>($"/configs/{appId}/default/application?label=canary");
        Assert.Equal("formal", afterAbandon.GetProperty("configurations").GetProperty("mode").GetString());
    }
}
