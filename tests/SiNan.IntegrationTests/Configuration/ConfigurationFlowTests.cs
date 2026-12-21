using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Application.Abstractions;
using SiNan.Domain.Configuration;
using SiNan.Domain.Governance;
using SiNan.Infrastructure.Persistence;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Configuration;

public class ConfigurationFlowTests(PostgresIdentityFactory factory) : IClassFixture<PostgresIdentityFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = factory.CreateClient();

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

    private static async Task<Guid> CreateApolloScopeAsync(HttpClient client, string appId)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/config/scopes/apollo",
            new { appId, environment = "DEV", cluster = "default", @namespace = "application", format = "Properties" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("scopeId").GetGuid();
    }

    [RequiresPostgresFact]
    public async Task Apollo_scope_supports_items_publish_rollback_history_and_notifications()
    {
        using var client = await CreateAdminClientAsync();
        var appId = $"orders-{Guid.NewGuid():n}";
        var protocolKey = $"{appId}+default+application";
        var internalKey = $"apollo:DEV:{appId}+default+application";
        var scopeId = await CreateApolloScopeAsync(client, appId);

        var duplicate = await client.PostAsJsonAsync(
            "/api/v1/config/scopes/apollo",
            new { appId, environment = "DEV", cluster = "default", @namespace = "application", format = "Properties" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        // Publishing an empty scope is rejected.
        var emptyPublish = await client.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/publish",
            new { name = "empty", comment = "should fail" });
        Assert.Equal(HttpStatusCode.BadRequest, emptyPublish.StatusCode);

        // Subscribe to the change stream before publishing.
        var notifier = factory.Services.GetRequiredService<IConfigChangeNotifier>();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var stream = notifier.SubscribeAsync([internalKey], cancellation.Token);
        await using var enumerator = stream.GetAsyncEnumerator(cancellation.Token);
        var firstChange = enumerator.MoveNextAsync();
        await Task.Delay(100, cancellation.Token);

        var firstItem = await client.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/items/timeout",
            new { value = "1000", type = "Number", comment = "request timeout" });
        Assert.Equal(HttpStatusCode.OK, firstItem.StatusCode);

        var secondItem = await client.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/items/batch",
            new { value = "200", type = "Number", comment = "batch size" });
        Assert.Equal(HttpStatusCode.OK, secondItem.StatusCode);

        var publish = await client.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/publish",
            new { name = "v1", comment = "first release" });
        Assert.Equal(HttpStatusCode.OK, publish.StatusCode);

        using var publishDocument = JsonDocument.Parse(await publish.Content.ReadAsStringAsync());
        Assert.Equal(1, publishDocument.RootElement.GetProperty("version").GetInt64());
        Assert.Contains("timeout", publishDocument.RootElement.GetProperty("configurationsJson").GetString());

        Assert.True(await firstChange);
        Assert.Equal(1, enumerator.Current.Version);
        Assert.Equal(internalKey, enumerator.Current.NotificationKey);

        // The publish also produced a transactional outbox event for other nodes.
        using (var verificationScope = factory.Services.CreateScope())
        {
            var dbContext = verificationScope.ServiceProvider.GetRequiredService<SiNanDbContext>();
            var events = dbContext.OutboxMessages
                .Where(message => message.EventType == "configuration.published")
                .Select(message => message.ResourceId)
                .ToArray();

            Assert.Contains(protocolKey, events);
        }

        // Second release after an item change.
        var secondChange = enumerator.MoveNextAsync();
        await Task.Delay(50, cancellation.Token);

        await client.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/items/timeout",
            new { value = "1500", type = "Number", comment = "request timeout" });

        var secondPublish = await client.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/publish",
            new { name = "v2", comment = "second release" });
        Assert.Equal(HttpStatusCode.OK, secondPublish.StatusCode);

        Assert.True(await secondChange);
        Assert.Equal(2, enumerator.Current.Version);

        // Rollback to version 1 creates a new release with the old content.
        var rollback = await client.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/rollback",
            new { targetVersion = 1, comment = "back to v1" });
        Assert.Equal(HttpStatusCode.OK, rollback.StatusCode);

        using var rollbackDocument = JsonDocument.Parse(await rollback.Content.ReadAsStringAsync());
        Assert.Equal(3, rollbackDocument.RootElement.GetProperty("version").GetInt64());
        Assert.Contains("\"timeout\":\"1000\"", rollbackDocument.RootElement.GetProperty("configurationsJson").GetString());

        var latest = await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/config/scopes/{scopeId}/releases/latest", Json);
        Assert.Equal(3, latest.GetProperty("version").GetInt64());

        var history = await client.GetFromJsonAsync<JsonElement>($"/api/v1/config/scopes/{scopeId}/history", Json);
        var operations = history.EnumerateArray().Select(entry => entry.GetProperty("operation").GetString()).ToArray();
        Assert.Contains("Publish", operations);
        Assert.Contains("Rollback", operations);

        // Items can be deleted with the delete permission.
        var delete = await client.DeleteAsync($"/api/v1/config/scopes/{scopeId}/items/batch");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Nacos_scope_publishes_content_with_md5()
    {
        using var client = await CreateAdminClientAsync();
        var dataId = $"app-{Guid.NewGuid():n}.yaml";

        var create = await client.PostAsJsonAsync(
            "/api/v1/config/scopes/nacos",
            new { namespaceId = "public", group = "DEFAULT_GROUP", dataId, format = "Yaml" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        using var createDocument = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var scopeId = createDocument.RootElement.GetProperty("scopeId").GetGuid();

        // Key/value items are not supported for Nacos scopes.
        var item = await client.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/items/key",
            new { value = "value", type = "String", comment = "not allowed" });
        Assert.Equal(HttpStatusCode.BadRequest, item.StatusCode);

        const string content = "server:\n  port: 8080\n";
        var setContent = await client.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/content",
            new { content });
        Assert.Equal(HttpStatusCode.NoContent, setContent.StatusCode);

        var publish = await client.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/publish",
            new { name = "v1", comment = "first" });
        Assert.Equal(HttpStatusCode.OK, publish.StatusCode);

        using var publishDocument = JsonDocument.Parse(await publish.Content.ReadAsStringAsync());
        Assert.Equal(content, publishDocument.RootElement.GetProperty("content").GetString());
        Assert.Equal(ConfigVersion.ComputeMd5(content), publishDocument.RootElement.GetProperty("md5").GetString());
        Assert.Equal(JsonValueKind.Null, publishDocument.RootElement.GetProperty("configurationsJson").ValueKind);
    }

    [RequiresPostgresFact]
    public async Task Publishing_requires_publish_permission_and_resource_grants_apply()
    {
        using var adminClient = await CreateAdminClientAsync();
        var ordersAppId = $"orders-{Guid.NewGuid():n}";
        var paymentsAppId = $"payments-{Guid.NewGuid():n}";
        var ordersScopeId = await CreateApolloScopeAsync(adminClient, ordersAppId);
        var paymentsScopeId = await CreateApolloScopeAsync(adminClient, paymentsAppId);

        foreach (var scopeId in new[] { ordersScopeId, paymentsScopeId })
        {
            await adminClient.PutAsJsonAsync(
                $"/api/v1/config/scopes/{scopeId}/items/key",
                new { value = "value", type = "String", comment = "seed" });
        }

        // A viewer may read but not publish.
        var viewerUsername = $"viewer-{Guid.NewGuid():n}";
        var createViewer = await adminClient.PostAsJsonAsync(
            "/api/v1/users",
            new { username = viewerUsername, password = "Viewer#Password1" });
        Assert.Equal(HttpStatusCode.Created, createViewer.StatusCode);

        using var viewerDocument = JsonDocument.Parse(await createViewer.Content.ReadAsStringAsync());
        var viewerId = viewerDocument.RootElement.GetProperty("userId").GetGuid();

        var roles = await adminClient.GetFromJsonAsync<JsonElement>("/api/v1/roles", Json);
        var viewerRoleId = roles
            .EnumerateArray()
            .First(role => role.GetProperty("name").GetString() == "viewer")
            .GetProperty("id")
            .GetGuid();

        var assign = await adminClient.PutAsJsonAsync(
            $"/api/v1/users/{viewerId}/roles",
            new { roleIds = new[] { viewerRoleId } });
        Assert.Equal(HttpStatusCode.NoContent, assign.StatusCode);

        using var viewerClient = factory.CreateClient();
        var viewerLogin = await viewerClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { username = viewerUsername, password = "Viewer#Password1" });
        using var viewerLoginDocument = JsonDocument.Parse(await viewerLogin.Content.ReadAsStringAsync());
        viewerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            viewerLoginDocument.RootElement.GetProperty("accessToken").GetString());

        var viewerRead = await viewerClient.GetAsync("/api/v1/config/scopes");
        Assert.Equal(HttpStatusCode.OK, viewerRead.StatusCode);

        var viewerPublish = await viewerClient.PostAsJsonAsync(
            $"/api/v1/config/scopes/{ordersScopeId}/publish",
            new { name = "denied", comment = "should be denied" });
        Assert.Equal(HttpStatusCode.Forbidden, viewerPublish.StatusCode);

        // A resource grant on the application allows publishing that scope only.
        var grant = await adminClient.PostAsJsonAsync(
            "/api/v1/grants",
            new
            {
                subjectType = "Role",
                subjectId = viewerRoleId,
                resourceType = "App",
                resourceId = ordersAppId,
                actions = "Publish"
            });
        Assert.Equal(HttpStatusCode.Created, grant.StatusCode);

        var allowedPublish = await viewerClient.PostAsJsonAsync(
            $"/api/v1/config/scopes/{ordersScopeId}/publish",
            new { name = "granted", comment = "allowed by grant" });
        Assert.Equal(HttpStatusCode.OK, allowedPublish.StatusCode);

        var otherPublish = await viewerClient.PostAsJsonAsync(
            $"/api/v1/config/scopes/{paymentsScopeId}/publish",
            new { name = "denied", comment = "other application" });
        Assert.Equal(HttpStatusCode.Forbidden, otherPublish.StatusCode);
    }

    [RequiresPostgresFact]
    public async Task Concurrent_scope_updates_are_rejected()
    {
        using var client = await CreateAdminClientAsync();
        var scopeId = await CreateApolloScopeAsync(client, $"inventory-{Guid.NewGuid():n}");

        using var firstScope = factory.Services.CreateScope();
        using var secondScope = factory.Services.CreateScope();

        var firstStore = firstScope.ServiceProvider.GetRequiredService<IConfigStore>();
        var secondStore = secondScope.ServiceProvider.GetRequiredService<IConfigStore>();

        var first = await firstStore.FindScopeAsync(scopeId);
        var second = await secondStore.FindScopeAsync(scopeId);

        Assert.NotNull(first);
        Assert.NotNull(second);

        first!.NextVersion(DateTimeOffset.UtcNow);
        second!.NextVersion(DateTimeOffset.UtcNow);

        await firstStore.SaveChangesAsync();

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => secondStore.SaveChangesAsync());
    }
}
