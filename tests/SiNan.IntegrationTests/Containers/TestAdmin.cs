using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace SiNan.IntegrationTests.Containers;

/// <summary>
/// Signs in as the first administrator on a node. The bootstrap is tolerant of a
/// conflict because the fixture database is shared by every node and test.
/// </summary>
internal static class TestAdmin
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<HttpClient> CreateAsync(WebApplicationFactory<Program> node)
    {
        var client = node.CreateClient();

        var bootstrap = await client.PostAsJsonAsync(
            "/api/v1/auth/bootstrap",
            new { username = "root", password = "Root#Password1", displayName = "Root" });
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

    public static async Task<Guid> CreateServiceAsync(HttpClient admin, string serviceName)
    {
        var response = await admin.PostAsJsonAsync(
            "/api/v1/registry/services",
            new { namespaceId = "public", groupName = "DEFAULT_GROUP", serviceName, isEphemeral = true });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    public static async Task RegisterInstanceAsync(HttpClient admin, Guid serviceId, int port)
    {
        var response = await admin.PostAsJsonAsync(
            $"/api/v1/registry/services/{serviceId}/instances",
            new { ip = "127.0.0.1", port, ephemeral = true, clusterName = "DEFAULT" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    public static async Task<IReadOnlyList<int>> DiscoverPortsAsync(HttpClient admin, Guid serviceId)
    {
        var response = await admin.GetFromJsonAsync<JsonElement>(
            $"/api/v1/registry/services/{serviceId}/discovery",
            Json);

        return response.GetProperty("instances")
            .EnumerateArray()
            .Select(instance => instance.GetProperty("port").GetInt32())
            .ToArray();
    }
}
