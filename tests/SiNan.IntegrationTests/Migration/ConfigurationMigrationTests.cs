using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SiNan.IntegrationTests.Identity;
using SiNan.Migration;
using Xunit;

namespace SiNan.IntegrationTests.Migration;

public class ConfigurationMigrationTests(PostgresIdentityFactory factory) : IClassFixture<PostgresIdentityFactory>
{
    [RequiresPostgresFact]
    public async Task Nacos_export_dry_run_then_import_is_idempotent()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"sinan-migration-{Guid.NewGuid():n}");
        var dryRunReport = Path.Combine(Path.GetTempPath(), $"sinan-migration-report-{Guid.NewGuid():n}.json");
        Directory.CreateDirectory(directory);

        try
        {
            const string dataId = "migrated-app.yaml";
            await File.WriteAllTextAsync(
                Path.Combine(directory, dataId),
                "server:\n  port: 8080\n");
            await File.WriteAllTextAsync(
                Path.Combine(directory, "metadata.json"),
                $$"""
                {
                  "configs": [
                    { "dataId": "{{dataId}}", "namespaceId": "public", "group": "DEFAULT_GROUP", "type": "yaml" }
                  ]
                }
                """);

            var (token, api) = await CreateAdminAsync();
            var dryCode = await RunAsync(
                ["nacos-export", "--input", directory, "--api", api, "--token", token, "--dry-run", "--report", dryRunReport]);
            Assert.Equal(0, dryCode);

            using var dryDocument = JsonDocument.Parse(await File.ReadAllTextAsync(dryRunReport));
            Assert.Equal(1, dryDocument.RootElement.GetProperty("created").GetInt32());
            Assert.True(dryDocument.RootElement.GetProperty("dryRun").GetBoolean());

            using (var client = await CreateAuthenticatedClientAsync(token))
            {
                var scopes = await client.GetFromJsonAsync<JsonElement>("/api/v1/config/scopes");
                Assert.DoesNotContain(scopes.EnumerateArray(), scope =>
                    scope.GetProperty("dataId").GetString() == dataId);
            }

            var importCode = await RunAsync(
                ["nacos-export", "--input", directory, "--api", api, "--token", token]);
            Assert.Equal(0, importCode);

            Guid scopeId;
            using (var client = await CreateAuthenticatedClientAsync(token))
            {
                var scopes = await client.GetFromJsonAsync<JsonElement>("/api/v1/config/scopes");
                var scope = Assert.Single(scopes.EnumerateArray(), item =>
                    item.GetProperty("dataId").GetString() == dataId
                    && item.GetProperty("group").GetString() == "DEFAULT_GROUP");
                scopeId = scope.GetProperty("id").GetGuid();

                var published = await client.GetAsync($"/api/v1/config/scopes/{scopeId}/releases/latest");
                Assert.Equal(HttpStatusCode.OK, published.StatusCode);
                using var release = JsonDocument.Parse(await published.Content.ReadAsStringAsync());
                Assert.Contains("port: 8080", release.RootElement.GetProperty("content").GetString());
            }

            // Re-running without --update-existing skips the existing scope.
            var repeatOutput = new StringWriter();
            var repeatCode = await RunAsync(
                ["nacos-export", "--input", directory, "--api", api, "--token", token],
                repeatOutput);
            Assert.Equal(0, repeatCode);
            Assert.Contains("skipped=1", repeatOutput.ToString());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
            if (File.Exists(dryRunReport))
            {
                File.Delete(dryRunReport);
            }
        }
    }

    [Fact]
    public void Apollo_format_normalization_maps_known_formats()
    {
        Assert.Equal("Properties", ApolloMySqlReader.NormalizeFormat("properties"));
        Assert.Equal("Yaml", ApolloMySqlReader.NormalizeFormat("yml"));
        Assert.Equal("Json", ApolloMySqlReader.NormalizeFormat("JSON"));
        Assert.Equal("Xml", ApolloMySqlReader.NormalizeFormat("xml"));
        Assert.Equal("Text", ApolloMySqlReader.NormalizeFormat("txt"));
        Assert.Equal("Properties", ApolloMySqlReader.NormalizeFormat("unknown"));
    }

    private Task<int> RunAsync(string[] args, TextWriter? output = null) =>
        SiNan.Migration.Program.RunAsync(
            args,
            output ?? TextWriter.Null,
            new HttpClient(new ForwardingHandler(factory.CreateClient())));

    private async Task<(string Token, string Api)> CreateAdminAsync()
    {
        using var client = factory.CreateClient();

        var bootstrap = await client.PostAsJsonAsync(
            "/api/v1/auth/bootstrap",
            new { username = "root", password = "Root#Password1" });
        Assert.True(bootstrap.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict);

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { username = "root", password = "Root#Password1" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var document = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        return (document.RootElement.GetProperty("accessToken").GetString()!, factory.CreateClient().BaseAddress!.ToString());
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>
    /// Forwards CLI requests to the in-memory test server without opening a socket.
    /// </summary>
    private sealed class ForwardingHandler(HttpClient inner) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            using var forwarded = new HttpRequestMessage(request.Method, request.RequestUri)
            {
                Content = request.Content
            };
            foreach (var header in request.Headers)
            {
                forwarded.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            return await inner.SendAsync(forwarded, cancellationToken);
        }
    }
}
