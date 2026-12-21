using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Apollo;

/// <summary>
/// Shared helpers for the Apollo compatibility tests: management authentication
/// and scope, item, branch and publish operations through the management API.
/// </summary>
internal sealed class ApolloTestContext(PostgresIdentityFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<HttpClient> CreateAdminClientAsync()
    {
        return await AuthenticateAsync(factory.CreateClient());
    }

    /// <summary>
    /// Bootstraps and signs in on an existing client. Tests that need a non
    /// default host configuration use this so that the management calls and the
    /// client calls reach the same host instance.
    /// </summary>
    public static async Task<HttpClient> AuthenticateAsync(HttpClient client)
    {
        var bootstrap = await client.PostAsJsonAsync(
            "/api/v1/auth/bootstrap",
            new { username = "root", password = "Root#Password1" });
        Assert.True(
            bootstrap.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict,
            $"unexpected bootstrap status {bootstrap.StatusCode}");

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { username = "root", password = "Root#Password1" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var document = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            document.RootElement.GetProperty("accessToken").GetString());

        return client;
    }

    public async Task<Guid> CreateScopeAsync(
        HttpClient admin,
        string appId,
        string namespaceName = "application",
        string cluster = "default",
        bool isPublic = false)
    {
        var response = await admin.PostAsJsonAsync(
            "/api/v1/config/scopes/apollo",
            new
            {
                appId,
                environment = "DEV",
                cluster,
                @namespace = namespaceName,
                format = "Properties",
                isPublic
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("scopeId").GetGuid();
    }

    public static async Task PutItemAsync(HttpClient admin, Guid scopeId, string key, string value)
    {
        var response = await admin.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/items/{key}",
            new { value, type = "String", comment = "test" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    public static async Task<JsonElement> PublishAsync(HttpClient admin, Guid scopeId, string? branchName = null)
    {
        var response = await admin.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/publish",
            new { name = "release", comment = "test", branchName });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    public static async Task CreateBranchAsync(
        HttpClient admin,
        Guid scopeId,
        string branchName,
        string clientAppId,
        IReadOnlyList<string> ipList,
        IReadOnlyList<string> labelList)
    {
        var response = await admin.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/branches",
            new
            {
                branchName,
                rules = new[]
                {
                    new { clientAppId, clientIpList = ipList, clientLabelList = labelList }
                }
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }
}
