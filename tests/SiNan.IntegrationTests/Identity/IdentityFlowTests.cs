using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace SiNan.IntegrationTests.Identity;

public class IdentityFlowTests(PostgresIdentityFactory factory) : IClassFixture<PostgresIdentityFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [RequiresPostgresFact]
    public async Task Management_operations_are_authorized_and_audited()
    {
        using var client = factory.CreateClient();

        // 1) Unauthenticated management requests are rejected.
        var anonymous = await client.GetAsync("/api/v1/users");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        // 2) Bootstrap creates the first administrator; a second attempt conflicts.
        var bootstrap = await client.PostAsJsonAsync(
            "/api/v1/auth/bootstrap",
            new { username = "root", password = "Root#Password1", displayName = "Root", email = "root@example.com" });
        Assert.Equal(HttpStatusCode.Created, bootstrap.StatusCode);

        var secondBootstrap = await client.PostAsJsonAsync(
            "/api/v1/auth/bootstrap",
            new { username = "root2", password = "Root#Password1" });
        Assert.Equal(HttpStatusCode.Conflict, secondBootstrap.StatusCode);

        // 3) Login rejects a wrong password and returns a flat token response.
        var wrongLogin = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { username = "root", password = "wrong" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrongLogin.StatusCode);

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { username = "root", password = "Root#Password1" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var loginDocument = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var rootToken = loginDocument.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(rootToken));
        Assert.True(loginDocument.RootElement.GetProperty("globalAdmin").GetBoolean());
        Assert.Equal("root", loginDocument.RootElement.GetProperty("username").GetString());
        Assert.True(loginDocument.RootElement.GetProperty("tokenTtl").GetInt32() > 0);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rootToken);

        // 4) The administrator can read identity data.
        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/me", Json);
        Assert.True(me.GetProperty("globalAdmin").GetBoolean());
        Assert.Contains(
            me.GetProperty("roles").EnumerateArray().Select(role => role.GetString()),
            role => role == "super-admin");

        // 5) Create a viewer user and bind the system viewer role.
        var createUser = await client.PostAsJsonAsync(
            "/api/v1/users",
            new { username = "viewer1", password = "Viewer#Password1", displayName = "Viewer", email = "viewer@example.com" });
        Assert.Equal(HttpStatusCode.Created, createUser.StatusCode);

        using var createdDocument = JsonDocument.Parse(await createUser.Content.ReadAsStringAsync());
        var viewerId = createdDocument.RootElement.GetProperty("userId").GetGuid();

        var roles = await client.GetFromJsonAsync<JsonElement>("/api/v1/roles", Json);
        var viewerRoleId = roles
            .EnumerateArray()
            .First(role => role.GetProperty("name").GetString() == "viewer")
            .GetProperty("id")
            .GetGuid();

        var assign = await client.PutAsJsonAsync(
            $"/api/v1/users/{viewerId}/roles",
            new { roleIds = new[] { viewerRoleId } });
        Assert.Equal(HttpStatusCode.NoContent, assign.StatusCode);

        // 6) Role isolation: the viewer may not manage identity data.
        using var viewerClient = factory.CreateClient();
        var viewerLogin = await viewerClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { username = "viewer1", password = "Viewer#Password1" });
        Assert.Equal(HttpStatusCode.OK, viewerLogin.StatusCode);

        using var viewerLoginDocument = JsonDocument.Parse(await viewerLogin.Content.ReadAsStringAsync());
        Assert.False(viewerLoginDocument.RootElement.GetProperty("globalAdmin").GetBoolean());

        viewerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            viewerLoginDocument.RootElement.GetProperty("accessToken").GetString());

        var viewerList = await viewerClient.GetAsync("/api/v1/users");
        Assert.Equal(HttpStatusCode.Forbidden, viewerList.StatusCode);

        var viewerCreate = await viewerClient.PostAsJsonAsync(
            "/api/v1/users",
            new { username = "intruder", password = "Intruder#Password1" });
        Assert.Equal(HttpStatusCode.Forbidden, viewerCreate.StatusCode);

        // 7) Management operations are audited, including denied attempts.
        var audit = await client.GetFromJsonAsync<JsonElement>("/api/v1/audit?take=200", Json);
        var operations = audit.EnumerateArray().Select(entry => entry.GetProperty("operationType").GetString()).ToArray();

        Assert.Contains("identity.user.create", operations);
        Assert.Contains("identity.user.set_roles", operations);
        Assert.Contains("identity.role.list", operations);

        var deniedEntries = audit
            .EnumerateArray()
            .Where(entry => entry.GetProperty("result").GetString() == "Denied")
            .Select(entry => entry.GetProperty("operationType").GetString())
            .ToArray();

        Assert.Contains("identity.user.list", deniedEntries);
        Assert.Contains("identity.user.create", deniedEntries);
    }
}
