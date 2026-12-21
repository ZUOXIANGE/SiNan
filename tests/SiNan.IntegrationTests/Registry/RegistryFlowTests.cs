using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Application.Abstractions;
using SiNan.Domain.Registry;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Registry;

public class RegistryFlowTests(PostgresIdentityFactory factory) : IClassFixture<PostgresIdentityFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<HttpClient> CreateAdminClientAsync()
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
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer",
            document.RootElement.GetProperty("accessToken").GetString());

        return client;
    }

    private static async Task<Guid> CreateServiceAsync(HttpClient admin, string serviceName, bool isEphemeral)
    {
        var response = await admin.PostAsJsonAsync(
            "/api/v1/registry/services",
            new { namespaceId = "public", groupName = "DEFAULT_GROUP", serviceName, isEphemeral });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> RegisterInstanceAsync(
        HttpClient admin,
        Guid serviceId,
        string ip,
        int port,
        bool ephemeral,
        double weight = 1.0)
    {
        var response = await admin.PostAsJsonAsync(
            $"/api/v1/registry/services/{serviceId}/instances",
            new { ip, port, weight, enabled = true, ephemeral, clusterName = "DEFAULT" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    private static async Task<JsonElement> GetDiscoveryAsync(HttpClient admin, Guid serviceId, bool healthyOnly = false)
    {
        var response = await admin.GetAsync($"/api/v1/registry/services/{serviceId}/discovery?healthyOnly={healthyOnly}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    [RequiresPostgresFact]
    public async Task Ephemeral_instances_register_renew_expire_and_deregister()
    {
        using var admin = await CreateAdminClientAsync();
        var serviceId = await CreateServiceAsync(admin, $"orders-{Guid.NewGuid():n}", isEphemeral: true);

        await RegisterInstanceAsync(admin, serviceId, "10.0.0.1", 8080, ephemeral: true);
        await RegisterInstanceAsync(admin, serviceId, "10.0.0.2", 8081, ephemeral: true);

        var initial = await GetDiscoveryAsync(admin, serviceId);
        Assert.Equal(2, initial.GetProperty("instances").GetArrayLength());
        Assert.All(
            initial.GetProperty("instances").EnumerateArray(),
            instance => Assert.True(instance.GetProperty("healthy").GetBoolean()));

        // Renew only the first instance; the second one must expire.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await Task.Delay(900);

            var heartbeat = await admin.PostAsync(
                $"/api/v1/registry/services/{serviceId}/instances/heartbeat?ip=10.0.0.1&port=8080&cluster=DEFAULT",
                null);
            Assert.Equal(HttpStatusCode.OK, heartbeat.StatusCode);
        }

        await Task.Delay(1500);

        var afterExpiry = await GetDiscoveryAsync(admin, serviceId);
        var ips = afterExpiry.GetProperty("instances").EnumerateArray()
            .Select(instance => instance.GetProperty("ip").GetString())
            .ToArray();

        Assert.Contains("10.0.0.1", ips);
        Assert.DoesNotContain("10.0.0.2", ips);

        var deregister = await admin.DeleteAsync(
            $"/api/v1/registry/services/{serviceId}/instances?ip=10.0.0.1&port=8080&cluster=DEFAULT");
        Assert.Equal(HttpStatusCode.NoContent, deregister.StatusCode);

        var afterDeregister = await GetDiscoveryAsync(admin, serviceId);
        Assert.Equal(0, afterDeregister.GetProperty("instances").GetArrayLength());
    }

    [RequiresPostgresFact]
    public async Task Persistent_instances_are_health_checked_and_kind_conflicts_are_rejected()
    {
        using var admin = await CreateAdminClientAsync();

        var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var healthyPort = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;

        try
        {
            var persistentServiceId = await CreateServiceAsync(admin, $"payments-{Guid.NewGuid():n}", isEphemeral: false);

            await RegisterInstanceAsync(admin, persistentServiceId, "127.0.0.1", healthyPort, ephemeral: false);
            await RegisterInstanceAsync(admin, persistentServiceId, "127.0.0.1", 1, ephemeral: false);

            // Persistent instances start unhealthy until the active probe succeeds.
            // The unreachable port can never become healthy, so it is the stable
            // assertion; the reachable one may already have been probed by the
            // time this test reads the discovery result.
            var initial = await GetDiscoveryAsync(admin, persistentServiceId);
            var initialUnreachable = initial.GetProperty("instances").EnumerateArray()
                .Single(instance => instance.GetProperty("port").GetInt32() == 1);
            Assert.False(initialUnreachable.GetProperty("healthy").GetBoolean());

            var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
            JsonElement? probed = null;

            while (DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(500);
                probed = await GetDiscoveryAsync(admin, persistentServiceId);

                var healthy = probed.Value.GetProperty("instances").EnumerateArray()
                    .Where(instance => instance.GetProperty("port").GetInt32() == healthyPort)
                    .Select(instance => instance.GetProperty("healthy").GetBoolean())
                    .FirstOrDefault();

                if (healthy)
                {
                    break;
                }
            }

            var instances = probed!.Value.GetProperty("instances").EnumerateArray().ToArray();
            var reachable = instances.Single(instance => instance.GetProperty("port").GetInt32() == healthyPort);
            var unreachable = instances.Single(instance => instance.GetProperty("port").GetInt32() == 1);

            Assert.True(reachable.GetProperty("healthy").GetBoolean());
            Assert.False(unreachable.GetProperty("healthy").GetBoolean());

            // A persistent instance cannot be registered on an ephemeral service.
            var ephemeralServiceId = await CreateServiceAsync(admin, $"shipping-{Guid.NewGuid():n}", isEphemeral: true);
            var conflict = await admin.PostAsJsonAsync(
                $"/api/v1/registry/services/{ephemeralServiceId}/instances",
                new { ip = "127.0.0.1", port = healthyPort, weight = 1.0, enabled = true, ephemeral = false, clusterName = "DEFAULT" });

            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            var body = await conflict.Content.ReadAsStringAsync();
            Assert.Contains("ephemeral service", body);
        }
        finally
        {
            listener.Stop();
        }
    }

    [RequiresPostgresFact]
    public async Task Instance_changes_notify_subscribers()
    {
        using var admin = await CreateAdminClientAsync();
        var serviceId = await CreateServiceAsync(admin, $"notifications-{Guid.NewGuid():n}", isEphemeral: true);

        var service = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/registry/services/{serviceId}", Json);
        var serviceKey = service.GetProperty("serviceKey").GetString()!;

        var notifier = factory.Services.GetRequiredService<IInstanceChangeNotifier>();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var stream = notifier.SubscribeAsync(serviceKey, cancellation.Token);
        await using var enumerator = stream.GetAsyncEnumerator(cancellation.Token);

        var registered = enumerator.MoveNextAsync();
        await Task.Delay(100, cancellation.Token);

        await RegisterInstanceAsync(admin, serviceId, "10.0.1.1", 9000, ephemeral: true);

        Assert.True(await registered);
        Assert.Equal(InstanceChangeType.Registered, enumerator.Current.ChangeType);
        Assert.Equal(serviceKey, enumerator.Current.ServiceKey);

        var deregistered = enumerator.MoveNextAsync();
        await Task.Delay(50, cancellation.Token);

        var response = await admin.DeleteAsync(
            $"/api/v1/registry/services/{serviceId}/instances?ip=10.0.1.1&port=9000&cluster=DEFAULT");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        Assert.True(await deregistered);
        Assert.Equal(InstanceChangeType.Deregistered, enumerator.Current.ChangeType);
    }

    [RequiresPostgresFact]
    public async Task Disabled_instances_are_hidden_from_discovery_but_visible_in_management()
    {
        using var admin = await CreateAdminClientAsync();
        var serviceId = await CreateServiceAsync(admin, $"toggles-{Guid.NewGuid():n}", isEphemeral: true);

        await RegisterInstanceAsync(admin, serviceId, "10.0.2.1", 9100, ephemeral: true);

        var update = await admin.PutAsJsonAsync(
            $"/api/v1/registry/services/{serviceId}/instances",
            new
            {
                ip = "10.0.2.1",
                port = 9100,
                clusterName = "DEFAULT",
                weight = 2.0,
                enabled = false,
                metadata = new Dictionary<string, string> { ["zone"] = "shanghai" }
            });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var discovery = await GetDiscoveryAsync(admin, serviceId);
        Assert.Equal(0, discovery.GetProperty("instances").GetArrayLength());

        var management = await admin.GetFromJsonAsync<JsonElement>(
            $"/api/v1/registry/services/{serviceId}/instances", Json);
        var instance = management.EnumerateArray().Single();

        Assert.False(instance.GetProperty("enabled").GetBoolean());
        Assert.Equal(2.0, instance.GetProperty("weight").GetDouble());
        Assert.Equal("shanghai", instance.GetProperty("metadata").GetProperty("zone").GetString());
    }
}
