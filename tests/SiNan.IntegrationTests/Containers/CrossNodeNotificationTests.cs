using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Application.Abstractions;
using SiNan.Domain.Registry;
using Xunit;

namespace SiNan.IntegrationTests.Containers;

/// <summary>
/// Two nodes that share PostgreSQL and Redis must behave like two replicas of a
/// deployment: a change on one node reaches the watchers of the other through the
/// Redis event channel, and a node never receives its own event twice.
/// </summary>
public class CrossNodeNotificationTests(SharedStateFixture fixture) : IClassFixture<SharedStateFixture>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [RequiresContainersFact]
    public async Task A_publish_on_one_node_wakes_a_long_poll_on_another()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        using var nodeA = fixture.CreateNode("node-a");
        using var nodeB = fixture.CreateNode("node-b");

        using var admin = await CreateAdminClientAsync(nodeA);
        using var watcher = nodeB.CreateClient();

        var appId = $"cross-{Guid.NewGuid():n}";
        var scopeId = await CreateApolloScopeAsync(admin, appId);

        await PutItemAsync(admin, scopeId, "first", "1");
        await PublishAsync(admin, scopeId, "v1");

        var notifications = Uri.EscapeDataString(
            "[{\"namespaceName\":\"application\",\"notificationId\":1}]");

        var poll = watcher.GetAsync(
            $"/notifications/v2?appId={appId}&cluster=default&notifications={notifications}");

        // Let the poll register and both nodes connect to the event channel.
        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.False(poll.IsCompleted, "the long poll returned before the publish");

        await PutItemAsync(admin, scopeId, "second", "2");
        await PublishAsync(admin, scopeId, "v2");

        var completed = await Task.WhenAny(poll, Task.Delay(TimeSpan.FromSeconds(30)));
        Assert.True(completed == poll, "the long poll on the other node did not wake");

        var response = await poll;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(2, document.RootElement[0].GetProperty("notificationId").GetInt64());
    }

    [RequiresContainersFact]
    public async Task An_instance_registered_on_one_node_notifies_a_subscriber_on_another()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        using var nodeA = fixture.CreateNode("node-a-registry");
        using var nodeB = fixture.CreateNode("node-b-registry");

        using var admin = await CreateAdminClientAsync(nodeA);

        var notifier = nodeB.Services.GetRequiredService<IInstanceChangeNotifier>();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(40));

        var received = new TaskCompletionSource<InstanceChangeEvent>(TaskCreationOptions.RunContinuationsAsynchronously);

        var reader = Task.Run(async () =>
        {
            await foreach (var change in notifier.SubscribeAllAsync(cancellation.Token))
            {
                if (change.ChangeType == InstanceChangeType.Registered)
                {
                    received.TrySetResult(change);
                    return;
                }
            }
        }, cancellation.Token);

        await Task.Delay(TimeSpan.FromSeconds(2));

        var serviceName = $"cross-service-{Guid.NewGuid():n}";
        var service = await admin.PostAsJsonAsync(
            "/api/v1/registry/services",
            new { namespaceId = "public", groupName = "DEFAULT_GROUP", serviceName, isEphemeral = true });
        Assert.Equal(HttpStatusCode.Created, service.StatusCode);

        using var serviceDocument = JsonDocument.Parse(await service.Content.ReadAsStringAsync());
        var serviceId = serviceDocument.RootElement.GetProperty("id").GetGuid();

        var register = await admin.PostAsJsonAsync(
            $"/api/v1/registry/services/{serviceId}/instances",
            new { ip = "127.0.0.1", port = 18090, ephemeral = true, clusterName = "DEFAULT" });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        var finished = await Task.WhenAny(received.Task, Task.Delay(TimeSpan.FromSeconds(30)));
        Assert.True(finished == received.Task, "the other node never received the registration");

        var change = await received.Task;
        Assert.Equal(InstanceChangeType.Registered, change.ChangeType);
        Assert.Contains(serviceName, change.ServiceKey, StringComparison.Ordinal);

        await cancellation.CancelAsync();
        await WaitForReaderAsync(reader);
    }

    [RequiresContainersFact]
    public async Task A_node_never_receives_its_own_event_twice()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        using var node = fixture.CreateNode("node-self");
        using var admin = await CreateAdminClientAsync(node);

        var notifier = node.Services.GetRequiredService<IInstanceChangeNotifier>();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(40));

        var received = new List<InstanceChangeEvent>();

        var reader = Task.Run(async () =>
        {
            await foreach (var change in notifier.SubscribeAllAsync(cancellation.Token))
            {
                lock (received)
                {
                    received.Add(change);
                }
            }
        }, cancellation.Token);

        await Task.Delay(TimeSpan.FromSeconds(2));

        var serviceName = $"self-service-{Guid.NewGuid():n}";
        var service = await admin.PostAsJsonAsync(
            "/api/v1/registry/services",
            new { namespaceId = "public", groupName = "DEFAULT_GROUP", serviceName, isEphemeral = true });
        Assert.Equal(HttpStatusCode.Created, service.StatusCode);

        using var serviceDocument = JsonDocument.Parse(await service.Content.ReadAsStringAsync());
        var serviceId = serviceDocument.RootElement.GetProperty("id").GetGuid();

        var register = await admin.PostAsJsonAsync(
            $"/api/v1/registry/services/{serviceId}/instances",
            new { ip = "127.0.0.1", port = 18091, ephemeral = true, clusterName = "DEFAULT" });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        // Give the Redis echo time to arrive; the node must ignore it.
        await Task.Delay(TimeSpan.FromSeconds(4));

        await cancellation.CancelAsync();
        await WaitForReaderAsync(reader);

        int registered;
        lock (received)
        {
            registered = received.Count(change =>
                change.ChangeType == InstanceChangeType.Registered
                && change.ServiceKey.Contains(serviceName, StringComparison.Ordinal));
        }

        Assert.Equal(1, registered);
    }

    /// <summary>Awaiting a cancelled subscription throws; the cancellation is expected.</summary>
    private static async Task WaitForReaderAsync(Task reader)
    {
        try
        {
            await reader;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task<HttpClient> CreateAdminClientAsync(WebApplicationFactory<Program> node)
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

    private static async Task<Guid> CreateApolloScopeAsync(HttpClient admin, string appId)
    {
        var response = await admin.PostAsJsonAsync(
            "/api/v1/config/scopes/apollo",
            new
            {
                appId,
                environment = "DEV",
                cluster = "default",
                @namespace = "application",
                format = "Properties"
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("scopeId").GetGuid();
    }

    private static async Task PutItemAsync(HttpClient admin, Guid scopeId, string key, string value)
    {
        var response = await admin.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/items/{key}",
            new { value, type = "String", comment = "cross node" });

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task PublishAsync(HttpClient admin, Guid scopeId, string name)
    {
        var response = await admin.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/publish",
            new { name, comment = "cross node" });

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }
}
