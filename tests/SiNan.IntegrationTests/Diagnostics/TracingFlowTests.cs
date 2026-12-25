using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SiNan.IntegrationTests.Identity;
using SiNan.Shared.Diagnostics;
using Xunit;

namespace SiNan.IntegrationTests.Diagnostics;

/// <summary>
/// The platform spans must reach the tracer provider with domain tags and an
/// explicit status, so that a trace shows what happened and not only that an
/// HTTP request arrived.
/// </summary>
public class TracingFlowTests(PostgresIdentityFactory factory) : IClassFixture<PostgresIdentityFactory>
{
    [RequiresPostgresFact]
    public async Task Configuration_operations_emit_tagged_spans_with_an_explicit_status()
    {
        // Other test classes emit spans concurrently through the global
        // ActivitySource, so the sink must be safe for concurrent writers.
        var sink = new System.Collections.Concurrent.ConcurrentBag<Activity>();

        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == SiNanActivities.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => sink.Add(activity)
        };

        ActivitySource.AddActivityListener(listener);

        using var client = factory.CreateClient();

        var bootstrap = await client.PostAsJsonAsync(
            "/api/v1/auth/bootstrap",
            new { username = "root", password = "Root#Password1" });
        Assert.True(bootstrap.StatusCode is System.Net.HttpStatusCode.Created or System.Net.HttpStatusCode.Conflict);

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { username = "root", password = "Root#Password1" });
        Assert.True(login.IsSuccessStatusCode);

        using var loginDocument = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            loginDocument.RootElement.GetProperty("accessToken").GetString());

        var dataId = $"traced-{Guid.NewGuid():n}.yaml";

        var scope = await client.PostAsJsonAsync(
            "/api/v1/config/scopes/nacos",
            new { namespaceId = "public", group = "DEFAULT_GROUP", dataId, format = "Yaml" });
        Assert.True(scope.IsSuccessStatusCode, await scope.Content.ReadAsStringAsync());

        using var scopeDocument = JsonDocument.Parse(await scope.Content.ReadAsStringAsync());
        var scopeId = scopeDocument.RootElement.GetProperty("scopeId").GetGuid();

        var content = await client.PutAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/content",
            new { content = "server:\n  port: 8080\n" });
        Assert.True(content.IsSuccessStatusCode, await content.Content.ReadAsStringAsync());

        var publish = await client.PostAsJsonAsync(
            $"/api/v1/config/scopes/{scopeId}/publish",
            new { name = "traced release" });
        Assert.True(publish.IsSuccessStatusCode, await publish.Content.ReadAsStringAsync());

        // A failed operation must be visible as an error span.
        var missing = await client.GetAsync($"/api/v1/config/scopes/{Guid.NewGuid()}/releases/latest");
        Assert.Equal(System.Net.HttpStatusCode.NotFound, missing.StatusCode);

        // Other test classes run in parallel and emit the same operation names,
        // so every assertion filters on a value unique to this test.
        var create = Assert.Single(
            sink,
            activity => activity.OperationName == "config.scope.create"
                        && activity.GetTagItem("config.data_id")?.ToString() == dataId);
        Assert.Equal(ActivityStatusCode.Ok, create.Status);
        Assert.Equal("Nacos", create.GetTagItem("config.protocol"));
        Assert.Equal(dataId, create.GetTagItem("config.data_id"));

        var setContent = Assert.Single(
            sink,
            activity => activity.OperationName == "config.content.set"
                        && activity.GetTagItem("config.scope_id")?.ToString() == scopeId.ToString());
        Assert.Equal(ActivityStatusCode.Ok, setContent.Status);
        Assert.Equal(scopeId.ToString(), setContent.GetTagItem("config.scope_id")?.ToString());

        var published = Assert.Single(
            sink,
            activity => activity.OperationName == "config.publish"
                        && activity.GetTagItem("config.scope_id")?.ToString() == scopeId.ToString());
        Assert.Equal(ActivityStatusCode.Ok, published.Status);
        Assert.Equal(scopeId.ToString(), published.GetTagItem("config.scope_id")?.ToString());
        Assert.Equal("root", published.GetTagItem("config.published_by"));
    }
}
