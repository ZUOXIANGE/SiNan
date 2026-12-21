using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Mcp;

/// <summary>
/// MCP acceptance: the tools are callable, they enforce permissions, every call
/// is audited, and a write tool never changes state on its own.
/// </summary>
public class McpToolTests(PostgresIdentityFactory factory) : IClassFixture<PostgresIdentityFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [RequiresPostgresFact]
    public async Task Tools_are_callable_authorized_and_audited()
    {
        using var admin = factory.CreateClient();

        var bootstrap = await admin.PostAsJsonAsync(
            "/api/v1/auth/bootstrap",
            new { username = "root", password = "Root#Password1" });
        Assert.True(
            bootstrap.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict,
            $"unexpected bootstrap status {bootstrap.StatusCode}");

        var login = await admin.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { username = "root", password = "Root#Password1" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var loginDocument = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var token = loginDocument.RootElement.GetProperty("accessToken").GetString()!;
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var scope = await admin.PostAsJsonAsync(
            "/api/v1/config/scopes/nacos",
            new { namespaceId = "public", group = "DEFAULT_GROUP", dataId = "mcp.yaml", format = "Yaml" });
        Assert.Equal(HttpStatusCode.Created, scope.StatusCode);

        using var scopeDocument = JsonDocument.Parse(await scope.Content.ReadAsStringAsync());
        var scopeId = scopeDocument.RootElement.GetProperty("scopeId").GetGuid();

        // 1) Anonymous callers cannot reach the MCP endpoint at all.
        using (var anonymousHttp = factory.CreateClient())
        {
            var anonymousTransport = new HttpClientTransport(
                new HttpClientTransportOptions { Endpoint = new Uri("http://localhost/mcp") },
                anonymousHttp);

            await Assert.ThrowsAnyAsync<Exception>(async () =>
            {
                await using var anonymousClient = await McpClient.CreateAsync(anonymousTransport);
                await anonymousClient.ListToolsAsync();
            });
        }

        // 2) An authenticated client sees the tools and can call them.
        var httpClient = factory.CreateClient();
        httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var transport = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri("http://localhost/mcp") },
            httpClient);

        await using var client = await McpClient.CreateAsync(transport);

        var tools = await client.ListToolsAsync();
        var names = tools.Select(tool => tool.Name).ToArray();

        Assert.Contains("list_namespaces", names);
        Assert.Contains("get_config", names);
        Assert.Contains("get_platform_health", names);
        Assert.Contains("publish_config", names);

        var listResult = await client.CallToolAsync("list_namespaces", new Dictionary<string, object?>());
        var listText = TextOf(listResult);
        Assert.Contains("mcp.yaml", listText);

        // 3) A write tool only creates an approval request.
        var publishResult = await client.CallToolAsync(
            "publish_config",
            new Dictionary<string, object?>
            {
                ["scopeId"] = scopeId.ToString(),
                ["name"] = "mcp release",
                ["reason"] = "integration test"
            });

        var publishText = TextOf(publishResult);
        Assert.Contains("Pending", publishText);
        Assert.Contains("approvalId", publishText);

        var latest = await admin.GetAsync($"/api/v1/config/scopes/{scopeId}/releases/latest");
        Assert.Equal(HttpStatusCode.NotFound, latest.StatusCode);

        // 4) Every tool call is audited.
        var audit = await admin.GetFromJsonAsync<JsonElement>("/api/v1/audit?take=200", Json);
        var operations = audit
            .EnumerateArray()
            .Select(entry => entry.GetProperty("operationType").GetString())
            .ToArray();

        Assert.Contains("mcp.list_namespaces", operations);
        Assert.Contains("mcp.publish_config", operations);

        // 5) A caller without the permission is denied and the denial is audited.
        var viewer = await admin.PostAsJsonAsync(
            "/api/v1/users",
            new { username = "mcp-viewer", password = "Viewer#Password1" });
        Assert.Equal(HttpStatusCode.Created, viewer.StatusCode);

        using var viewerDocument = JsonDocument.Parse(await viewer.Content.ReadAsStringAsync());
        var viewerId = viewerDocument.RootElement.GetProperty("userId").GetGuid();

        var roles = await admin.GetFromJsonAsync<JsonElement>("/api/v1/roles", Json);
        var auditorRole = roles
            .EnumerateArray()
            .First(role => role.GetProperty("name").GetString() == "auditor")
            .GetProperty("id")
            .GetGuid();

        var assign = await admin.PutAsJsonAsync(
            $"/api/v1/users/{viewerId}/roles",
            new { roleIds = new[] { auditorRole } });
        Assert.Equal(HttpStatusCode.NoContent, assign.StatusCode);

        var viewerLogin = await admin.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { username = "mcp-viewer", password = "Viewer#Password1" });
        Assert.Equal(HttpStatusCode.OK, viewerLogin.StatusCode);

        using var viewerLoginDocument = JsonDocument.Parse(await viewerLogin.Content.ReadAsStringAsync());
        var viewerToken = viewerLoginDocument.RootElement.GetProperty("accessToken").GetString()!;

        var viewerHttp = factory.CreateClient();
        viewerHttp.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewerToken);

        var viewerTransport = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri("http://localhost/mcp") },
            viewerHttp);

        await using var viewerClient = await McpClient.CreateAsync(viewerTransport);
        var denied = await viewerClient.CallToolAsync("list_namespaces", new Dictionary<string, object?>());
        var deniedText = TextOf(denied);

        Assert.Contains("false", deniedText);
        Assert.Contains("Permission", deniedText);

        var auditAfter = await admin.GetFromJsonAsync<JsonElement>("/api/v1/audit?take=200", Json);
        var deniedEntries = auditAfter
            .EnumerateArray()
            .Where(entry => entry.GetProperty("result").GetString() == "Denied")
            .Select(entry => entry.GetProperty("operationType").GetString())
            .ToArray();

        Assert.Contains("mcp.list_namespaces", deniedEntries);
    }

    private static string TextOf(CallToolResult result) =>
        string.Join(
            "\n",
            result.Content.OfType<TextContentBlock>().Select(block => block.Text));
}
