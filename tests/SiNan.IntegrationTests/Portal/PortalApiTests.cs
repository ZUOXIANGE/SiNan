using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Portal;

/// <summary>
/// Covers the portal facing APIs: the overview aggregation, the permission
/// catalog, the self observability summary and scope deletion. Every overview
/// section must stay empty for a caller that may not view the domain.
/// </summary>
public class PortalApiTests(PostgresIdentityFactory factory) : IClassFixture<PostgresIdentityFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [RequiresPostgresFact]
    public async Task Portal_apis_are_authorized_and_reflect_the_platform_state()
    {
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/observability/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/permissions")).StatusCode);

        var bootstrap = await client.PostAsJsonAsync(
            "/api/v1/auth/bootstrap",
            new { username = "root", password = "Root#Password1", displayName = "Root", email = "root@example.com" });
        Assert.Equal(HttpStatusCode.Created, bootstrap.StatusCode);

        var token = await LoginAsync(client, "root", "Root#Password1");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // The permission catalog drives the role editor.
        var catalog = await client.GetFromJsonAsync<JsonElement>("/api/v1/permissions", Json);
        Assert.Equal(12, catalog.GetArrayLength());
        Assert.Contains(
            catalog.EnumerateArray().Select(entry => entry.GetProperty("code").GetString()),
            code => code == "config:publish");
        Assert.All(
            catalog.EnumerateArray(),
            entry => Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("description").GetString())));

        // Configuration state: one scope with a published release.
        var scope = await client.PostAsJsonAsync(
            "/api/v1/config/scopes/nacos",
            new { namespaceId = "public", group = "DEFAULT_GROUP", dataId = "portal.yaml", format = "Yaml" });
        Assert.Equal(HttpStatusCode.Created, scope.StatusCode);

        using var scopeDocument = JsonDocument.Parse(await scope.Content.ReadAsStringAsync());
        var scopeId = scopeDocument.RootElement.GetProperty("scopeId").GetGuid();

        var content = await client.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/content",
            new { content = "server:\n  port: 8080\n" });
        Assert.True(content.IsSuccessStatusCode, await content.Content.ReadAsStringAsync());

        var publish = await client.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/publish",
            new { name = "portal", comment = "portal test" });
        Assert.True(publish.IsSuccessStatusCode, await publish.Content.ReadAsStringAsync());

        // Registry state: one service with one instance.
        var service = await client.PostAsJsonAsync(
            "/api/v1/registry/services",
            new { namespaceId = "public", groupName = "DEFAULT_GROUP", serviceName = "portal-service" });
        Assert.Equal(HttpStatusCode.Created, service.StatusCode);

        using var serviceDocument = JsonDocument.Parse(await service.Content.ReadAsStringAsync());
        var serviceId = serviceDocument.RootElement.GetProperty("id").GetGuid();

        var register = await client.PostAsJsonAsync(
            $"/api/v1/registry/services/{serviceId}/instances",
            new { ip = "127.0.0.1", port = 19999, ephemeral = true });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        var overview = await client.GetFromJsonAsync<JsonElement>("/api/v1/overview", Json);
        Assert.True(overview.GetProperty("sections").GetProperty("configuration").GetBoolean());
        Assert.True(overview.GetProperty("sections").GetProperty("registry").GetBoolean());

        var counts = overview.GetProperty("counts");
        Assert.Equal(1, counts.GetProperty("configScopes").GetInt32());
        Assert.Equal(1, counts.GetProperty("services").GetInt32());
        Assert.True(counts.GetProperty("instancesOnline").GetInt32() >= 1);

        Assert.Contains(
            overview.GetProperty("recentConfigChanges").EnumerateArray(),
            change => change.GetProperty("displayName").GetString()!.Contains("portal.yaml", StringComparison.Ordinal));

        // The activity feed is filled asynchronously from the change notifier.
        var serviceChanges = await WaitForAsync(
            async () =>
            {
                var current = await client.GetFromJsonAsync<JsonElement>("/api/v1/overview", Json);
                return current.GetProperty("recentServiceChanges").EnumerateArray().ToArray();
            },
            entries => entries.Length > 0);

        Assert.Contains(
            serviceChanges,
            entry => entry.GetProperty("serviceKey").GetString()!.Contains("portal-service", StringComparison.Ordinal));

        // Self observability reports the node, the runtime and the health checks.
        var observability = await client.GetFromJsonAsync<JsonElement>("/api/v1/observability/summary", Json);
        Assert.Equal("Healthy", observability.GetProperty("health").GetProperty("status").GetString());
        Assert.Contains(
            observability.GetProperty("health").GetProperty("checks").EnumerateArray(),
            check => check.GetProperty("name").GetString() == "postgres");
        Assert.True(observability.GetProperty("runtime").GetProperty("workingSetBytes").GetInt64() > 0);
        Assert.True(observability.GetProperty("node").GetProperty("uptimeSeconds").GetInt64() >= 0);
        Assert.True(observability.GetProperty("nacos").GetProperty("connections").GetInt32() >= 0);

        // A caller without the view permissions only sees empty sections.
        var createAuditor = await client.PostAsJsonAsync(
            "/api/v1/users",
            new { username = "auditor1", password = "Auditor#Password1" });
        Assert.Equal(HttpStatusCode.Created, createAuditor.StatusCode);

        using var auditorDocument = JsonDocument.Parse(await createAuditor.Content.ReadAsStringAsync());
        var auditorId = auditorDocument.RootElement.GetProperty("userId").GetGuid();

        var roles = await client.GetFromJsonAsync<JsonElement>("/api/v1/roles", Json);
        var auditorRoleId = roles
            .EnumerateArray()
            .First(role => role.GetProperty("name").GetString() == "auditor")
            .GetProperty("id")
            .GetGuid();

        var assign = await client.PutAsJsonAsync(
            $"/api/v1/users/{auditorId}/roles",
            new { roleIds = new[] { auditorRoleId } });
        Assert.Equal(HttpStatusCode.NoContent, assign.StatusCode);

        using var auditorClient = factory.CreateClient();
        auditorClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            await LoginAsync(auditorClient, "auditor1", "Auditor#Password1"));

        var restricted = await auditorClient.GetFromJsonAsync<JsonElement>("/api/v1/overview", Json);
        Assert.False(restricted.GetProperty("sections").GetProperty("configuration").GetBoolean());
        Assert.False(restricted.GetProperty("sections").GetProperty("registry").GetBoolean());
        Assert.Equal(0, restricted.GetProperty("counts").GetProperty("configScopes").GetInt32());
        Assert.Equal(0, restricted.GetProperty("counts").GetProperty("services").GetInt32());
        Assert.Empty(restricted.GetProperty("recentConfigChanges").EnumerateArray());
        Assert.Empty(restricted.GetProperty("recentServiceChanges").EnumerateArray());

        // Deleting a scope removes it from the management surface.
        var delete = await client.DeleteAsync($"/api/v1/config/scopes/{scopeId}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var afterDelete = await client.GetAsync($"/api/v1/config/scopes/{scopeId}");
        Assert.Equal(HttpStatusCode.NotFound, afterDelete.StatusCode);
    }

    private static async Task<string> LoginAsync(HttpClient client, string username, string password)
    {
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var document = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("accessToken").GetString()!;
    }

    private static async Task<T> WaitForAsync<T>(Func<Task<T>> read, Func<T, bool> predicate)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        T current = await read();

        while (!predicate(current) && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(100);
            current = await read();
        }

        Assert.True(predicate(current), "the expected state did not appear within 10 seconds");
        return current;
    }
}
