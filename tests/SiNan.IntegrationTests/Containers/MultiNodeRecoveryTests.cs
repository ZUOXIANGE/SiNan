using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using SiNan.IntegrationTests.Apollo;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Containers;

/// <summary>
/// Covers the remaining 12.5 multi-node requirements: node crash and recovery,
/// client reconnection to a surviving node, and convergence after many
/// alternating updates on two nodes sharing PostgreSQL and Redis.
/// </summary>
public class MultiNodeRecoveryTests(SharedStateFixture fixture) : IClassFixture<SharedStateFixture>
{
    [RequiresContainersFact]
    public async Task Publishing_and_instances_survive_a_node_crash_and_a_replacement_node_converges()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        using var nodeA = fixture.CreateNode("crash-node-a");
        using var nodeB = fixture.CreateNode("crash-node-b");
        using var adminA = await AuthenticateAsync(nodeA);

        var appId = $"crash-{Guid.NewGuid():n}";
        var scopeId = await CreateApolloScopeAsync(adminA, appId);
        await PutItemAsync(adminA, scopeId, "stage", "1");
        await PublishAsync(adminA, scopeId, "v1");

        var serviceName = $"crash-service-{Guid.NewGuid():n}";
        var serviceId = await CreateServiceAsync(adminA, serviceName);
        await RegisterInstanceAsync(adminA, serviceId, 18501);

        // Crash node A by disposing its host. Node B must continue to serve both
        // the configuration release and the ephemeral instance held in Redis.
        nodeA.Dispose();

        using var adminB = await AuthenticateAsync(nodeB);
        Assert.Equal("1", await ReadConfigValueAsync(adminB, appId, "stage"));
        Assert.Contains(18501, await ReadInstancePortsAsync(adminB, serviceName));

        await PutItemAsync(adminB, scopeId, "stage", "2");
        await PublishAsync(adminB, scopeId, "v2");
        await RegisterInstanceAsync(adminB, serviceId, 18502);

        // A replacement node joining the cluster must observe the current state.
        using var nodeC = fixture.CreateNode("crash-node-c");
        using var adminC = await AuthenticateAsync(nodeC);

        await WaitUntilAsync(async () =>
            await ReadConfigValueAsync(adminC, appId, "stage") == "2"
            && (await ReadInstancePortsAsync(adminC, serviceName)).Contains(18502),
            TimeSpan.FromSeconds(20));
    }

    [RequiresContainersFact]
    public async Task A_long_polling_client_reconnects_to_the_surviving_node()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        using var nodeA = fixture.CreateNode("reconnect-node-a");
        using var nodeB = fixture.CreateNode("reconnect-node-b");
        using var adminA = await AuthenticateAsync(nodeA);
        using var adminB = await AuthenticateAsync(nodeB);

        var appId = $"reconnect-{Guid.NewGuid():n}";
        var scopeId = await CreateApolloScopeAsync(adminA, appId);
        await PutItemAsync(adminA, scopeId, "flag", "off");
        await PublishAsync(adminA, scopeId, "v1");

        using var clientA = nodeA.CreateClient();
        using var clientB = nodeB.CreateClient();

        var notifications = Uri.EscapeDataString(
            "[{\"namespaceName\":\"application\",\"notificationId\":1}]");
        var path = $"/notifications/v2?appId={appId}&cluster=default&notifications={notifications}";

        var poll = clientA.GetAsync(path);
        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.False(poll.IsCompleted);

        // Node A disappears while the client is waiting. The poll fails, so the
        // client reconnects to node B and observes the next release.
        nodeA.Dispose();
        await Assert.ThrowsAnyAsync<Exception>(async () => await poll);

        await PutItemAsync(adminB, scopeId, "flag", "on");
        await PublishAsync(adminB, scopeId, "v2");

        var recovered = await clientB.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
        using var document = JsonDocument.Parse(await recovered.Content.ReadAsStringAsync());
        Assert.Equal(2, document.RootElement[0].GetProperty("notificationId").GetInt64());
        Assert.Equal("on", await ReadConfigValueAsync(adminB, appId, "flag"));
    }

    [RequiresContainersFact]
    public async Task Alternating_updates_on_two_nodes_converge_without_drift()
    {
        Assert.True(fixture.IsAvailable, fixture.UnavailableReason);

        using var nodeA = fixture.CreateNode("converge-node-a");
        using var nodeB = fixture.CreateNode("converge-node-b");
        using var adminA = await AuthenticateAsync(nodeA);
        using var adminB = await AuthenticateAsync(nodeB);

        var appId = $"converge-{Guid.NewGuid():n}";
        var scopeId = await CreateApolloScopeAsync(adminA, appId);
        await PutItemAsync(adminA, scopeId, "round", "0");
        await PublishAsync(adminA, scopeId, "v0");

        var serviceName = $"converge-service-{Guid.NewGuid():n}";
        var serviceId = await CreateServiceAsync(adminA, serviceName);

        for (var round = 1; round <= 8; round++)
        {
            var publisher = round % 2 == 0 ? adminB : adminA;
            await PutItemAsync(publisher, scopeId, "round", round.ToString());
            await PublishAsync(publisher, scopeId, $"v{round}");
            await RegisterInstanceAsync(publisher, serviceId, 18600 + round);

            // Heartbeat on the other node to exercise cross-node state ownership.
            var heartbeatClient = round % 2 == 0 ? adminA : adminB;
            var heartbeat = await heartbeatClient.PostAsJsonAsync(
                $"/api/v1/registry/services/{serviceId}/instances/heartbeat?ip=127.0.0.1&port={18600 + round}&cluster=DEFAULT",
                new { });
            Assert.True(
                heartbeat.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent or HttpStatusCode.NotFound,
                await heartbeat.Content.ReadAsStringAsync());
        }

        await WaitUntilAsync(async () =>
        {
            var valueA = await ReadConfigValueAsync(adminA, appId, "round");
            var valueB = await ReadConfigValueAsync(adminB, appId, "round");
            var portsA = await ReadInstancePortsAsync(adminA, serviceName);
            var portsB = await ReadInstancePortsAsync(adminB, serviceName);

            return valueA == "8" && valueB == "8"
                   && portsA.Count == 8 && portsB.Count == 8
                   && portsA.Order().SequenceEqual(portsB.Order());
        }, TimeSpan.FromSeconds(25));
    }

    private static async Task<HttpClient> AuthenticateAsync(WebApplicationFactory<Program> node)
    {
        var client = node.CreateClient();
        return await ApolloTestContext.AuthenticateAsync(client);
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
            new { value, type = "String", comment = "multi-node recovery" });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task PublishAsync(HttpClient admin, Guid scopeId, string name)
    {
        var response = await admin.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/publish",
            new { name, comment = "multi-node recovery" });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<string?> ReadConfigValueAsync(HttpClient admin, string appId, string key)
    {
        var response = await admin.GetAsync($"/configs/{appId}/default/application");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("configurations").TryGetProperty(key, out var value)
            ? value.GetString()
            : null;
    }

    private static async Task<Guid> CreateServiceAsync(HttpClient admin, string serviceName)
    {
        var response = await admin.PostAsJsonAsync(
            "/api/v1/registry/services",
            new { namespaceId = "public", groupName = "DEFAULT_GROUP", serviceName, isEphemeral = true });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task RegisterInstanceAsync(HttpClient admin, Guid serviceId, int port)
    {
        var response = await admin.PostAsJsonAsync(
            $"/api/v1/registry/services/{serviceId}/instances",
            new { ip = "127.0.0.1", port, ephemeral = true, clusterName = "DEFAULT" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<List<int>> ReadInstancePortsAsync(HttpClient admin, string serviceName)
    {
        var response = await admin.GetAsync("/api/v1/registry/services?namespaceId=public");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var service = document.RootElement.EnumerateArray()
            .Single(item => item.GetProperty("serviceName").GetString() == serviceName);
        var serviceId = service.GetProperty("id").GetGuid();

        var instances = await admin.GetAsync($"/api/v1/registry/services/{serviceId}/instances");
        Assert.Equal(HttpStatusCode.OK, instances.StatusCode);
        using var instanceDocument = JsonDocument.Parse(await instances.Content.ReadAsStringAsync());
        return instanceDocument.RootElement.EnumerateArray()
            .Select(item => item.GetProperty("port").GetInt32())
            .ToList();
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> predicate, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await predicate())
            {
                return;
            }

            await Task.Delay(250);
        }

        Assert.Fail($"the nodes did not converge within {timeout}");
    }
}
