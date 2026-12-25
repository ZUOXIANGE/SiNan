using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Application.Abstractions;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Subscription;

public class SubscriptionApiTests(PostgresIdentityFactory factory) : IClassFixture<PostgresIdentityFactory>
{
    [RequiresPostgresFact]
    public async Task Subscription_snapshot_endpoint_is_permission_checked_and_returns_active_connections()
    {
        using var anonymous = factory.CreateClient();
        var unauthorized = await anonymous.GetAsync("/api/v1/registry/subscriptions");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        using var admin = await CreateAdminAsync();

        var provider = factory.Services.GetRequiredService<ISubscriptionSnapshotProvider>();
        Assert.NotNull(provider);

        var response = await admin.GetAsync("/api/v1/registry/subscriptions");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(0, document.RootElement.GetProperty("connections").GetInt32());
        Assert.Equal(0, document.RootElement.GetProperty("serviceSubscriptionCount").GetInt32());
        Assert.Empty(document.RootElement.GetProperty("items").EnumerateArray());
    }

    [RequiresPostgresFact]
    public async Task Scalar_api_reference_is_served_alongside_openapi_json()
    {
        using var client = factory.CreateClient();

        var ui = await client.GetAsync("/api-reference");
        Assert.Equal(HttpStatusCode.OK, ui.StatusCode);
        Assert.Contains("text/html", ui.Content.Headers.ContentType?.MediaType, StringComparison.OrdinalIgnoreCase);

        var openApi = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApi.StatusCode);
        Assert.Contains("/api/v1/registry/subscriptions", await openApi.Content.ReadAsStringAsync());
    }

    private async Task<HttpClient> CreateAdminAsync()
    {
        var client = factory.CreateClient();

        var bootstrap = await client.PostAsJsonAsync(
            "/api/v1/auth/bootstrap",
            new { username = "root", password = "Root#Password1" });
        Assert.True(bootstrap.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict);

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
}
