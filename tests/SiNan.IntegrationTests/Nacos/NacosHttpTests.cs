using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SiNan.IntegrationTests.Identity;
using Xunit;

namespace SiNan.IntegrationTests.Nacos;

/// <summary>
/// Raw HTTP tests for the Nacos 3.x client API and the authentication endpoints,
/// asserting the response shapes observed against Nacos 3.3.1.
/// </summary>
public class NacosHttpTests(NacosHostFixture fixture) : IClassFixture<NacosHostFixture>
{
    private static FormUrlEncodedContent Form(params (string Key, string Value)[] values) =>
        new(values.Select(pair => new KeyValuePair<string, string>(pair.Key, pair.Value)));

    private static async Task<string> LoginAsync(HttpClient client)
    {
        var response = await client.PostAsync(
            "/nacos/v3/auth/user/login",
            Form(("username", "nacos"), ("password", "nacos")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("accessToken").GetString()!;
    }

    [RequiresPostgresFact]
    public async Task Authentication_endpoints_match_the_nacos_behaviour()
    {
        Assert.True(fixture.IsAvailable);
        await fixture.EnsureAdminAsync();

        using var client = new HttpClient { BaseAddress = new Uri(fixture.BaseUrl) };

        var wrong = await client.PostAsync(
            "/nacos/v3/auth/user/login",
            Form(("username", "nacos"), ("password", "wrong")));

        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
        Assert.Contains("User not found", await wrong.Content.ReadAsStringAsync());

        var login = await client.PostAsync(
            "/nacos/v3/auth/user/login",
            Form(("username", "nacos"), ("password", "nacos")));

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var document = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("accessToken").GetString()));
        Assert.True(root.GetProperty("tokenTtl").GetInt32() > 0);
        Assert.True(root.GetProperty("globalAdmin").GetBoolean());
        Assert.Equal("nacos", root.GetProperty("username").GetString());

        var secondBootstrap = await client.PostAsync("/nacos/v3/auth/user/admin", Form(("password", "nacos")));
        Assert.Contains("409", await secondBootstrap.Content.ReadAsStringAsync());
    }

    [RequiresPostgresFact]
    public async Task Config_client_api_requires_authentication_and_serves_releases()
    {
        Assert.True(fixture.IsAvailable);
        await fixture.EnsureAdminAsync();

        using var client = new HttpClient { BaseAddress = new Uri(fixture.BaseUrl) };

        var anonymous = await client.GetAsync(
            "/nacos/v3/client/cs/config?dataId=probe&groupName=DEFAULT_GROUP&namespaceId=public");

        Assert.Equal(HttpStatusCode.Forbidden, anonymous.StatusCode);
        var anonymousBody = await anonymous.Content.ReadAsStringAsync();
        Assert.Contains("10001", anonymousBody);
        Assert.Contains("access denied", anonymousBody);

        var token = await LoginAsync(client);
        client.DefaultRequestHeaders.Add("accessToken", token);
        client.DefaultRequestHeaders.Add("Authorization", $"Bearer {token}");

        var dataId = $"http-{Guid.NewGuid():n}.yaml";

        var scope = await client.PostAsJsonAsync(
            "/api/v1/config/scopes/nacos",
            new { namespaceId = "public", group = "DEFAULT_GROUP", dataId, format = "Yaml" });
        Assert.Equal(HttpStatusCode.Created, scope.StatusCode);

        using var scopeDocument = JsonDocument.Parse(await scope.Content.ReadAsStringAsync());
        var scopeId = scopeDocument.RootElement.GetProperty("scopeId").GetGuid();

        var content = await client.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/content",
            new { content = "server:\n  port: 8080\n" });
        Assert.Equal(HttpStatusCode.NoContent, content.StatusCode);

        var publish = await client.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/publish",
            new { name = "http", comment = "http test" });
        Assert.Equal(HttpStatusCode.OK, publish.StatusCode);

        var read = await client.GetAsync(
            $"/nacos/v3/client/cs/config?dataId={dataId}&groupName=DEFAULT_GROUP&namespaceId=public");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        using var readDocument = JsonDocument.Parse(await read.Content.ReadAsStringAsync());
        var envelope = readDocument.RootElement;
        Assert.Equal(0, envelope.GetProperty("code").GetInt32());
        Assert.Contains("port: 8080", envelope.GetProperty("data").GetProperty("content").GetString());
        Assert.False(string.IsNullOrWhiteSpace(envelope.GetProperty("data").GetProperty("md5").GetString()));

        var missing = await client.GetAsync(
            "/nacos/v3/client/cs/config?dataId=absent-config&groupName=DEFAULT_GROUP&namespaceId=public");
        using var missingDocument = JsonDocument.Parse(await missing.Content.ReadAsStringAsync());
        Assert.Equal(20004, missingDocument.RootElement.GetProperty("code").GetInt32());
    }

    [RequiresPostgresFact]
    public async Task Instance_client_api_registers_lists_beats_and_deregisters()
    {
        Assert.True(fixture.IsAvailable);
        await fixture.EnsureAdminAsync();

        using var client = new HttpClient { BaseAddress = new Uri(fixture.BaseUrl) };
        var token = await LoginAsync(client);
        client.DefaultRequestHeaders.Add("accessToken", token);

        var serviceName = $"http-orders-{Guid.NewGuid():n}";
        var query = $"namespaceId=public&groupName=DEFAULT_GROUP&serviceName={serviceName}&ip=127.0.0.1&port=19080&ephemeral=true&clusterName=DEFAULT";

        var register = await client.PostAsync($"/nacos/v3/client/ns/instance?{query}", null);
        using var registerDocument = JsonDocument.Parse(await register.Content.ReadAsStringAsync());
        Assert.Equal(0, registerDocument.RootElement.GetProperty("code").GetInt32());

        var list = await client.GetAsync(
            $"/nacos/v3/client/ns/instance/list?namespaceId=public&groupName=DEFAULT_GROUP&serviceName={serviceName}");
        using var listDocument = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        var instances = listDocument.RootElement.GetProperty("data");
        Assert.Equal(1, instances.GetArrayLength());
        Assert.Equal(19080, instances[0].GetProperty("port").GetInt32());

        var heartbeat = await client.PostAsync($"/nacos/v3/client/ns/instance?{query}&heartBeat=true", null);
        using var heartbeatDocument = JsonDocument.Parse(await heartbeat.Content.ReadAsStringAsync());
        Assert.Equal(0, heartbeatDocument.RootElement.GetProperty("code").GetInt32());

        var unknownHeartbeat = await client.PostAsync(
            $"/nacos/v3/client/ns/instance?namespaceId=public&groupName=DEFAULT_GROUP&serviceName={serviceName}&ip=127.0.0.1&port=19999&heartBeat=true",
            null);
        using var unknownDocument = JsonDocument.Parse(await unknownHeartbeat.Content.ReadAsStringAsync());
        Assert.Equal(21003, unknownDocument.RootElement.GetProperty("code").GetInt32());

        var deregister = await client.DeleteAsync($"/nacos/v3/client/ns/instance?{query}");
        using var deregisterDocument = JsonDocument.Parse(await deregister.Content.ReadAsStringAsync());
        Assert.Equal(0, deregisterDocument.RootElement.GetProperty("code").GetInt32());

        var afterDeregister = await client.GetAsync(
            $"/nacos/v3/client/ns/instance/list?namespaceId=public&groupName=DEFAULT_GROUP&serviceName={serviceName}");
        using var afterDocument = JsonDocument.Parse(await afterDeregister.Content.ReadAsStringAsync());
        Assert.Equal(0, afterDocument.RootElement.GetProperty("data").GetArrayLength());
    }
}
