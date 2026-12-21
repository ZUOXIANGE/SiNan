using System.Net;
using System.Net.Http.Json;
using SiNan.WebApi.Endpoints;
using Xunit;

namespace SiNan.IntegrationTests;

public class PlatformApiTests(SiNanWebAppFactory factory) : IClassFixture<SiNanWebAppFactory>
{
    [Fact]
    public async Task Liveness_probe_returns_ok()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Platform_info_lists_modules()
    {
        using var client = factory.CreateClient();

        var info = await client.GetFromJsonAsync<PlatformInfo>("/api/v1/platform/info");

        Assert.NotNull(info);
        Assert.Equal("SiNan", info!.Name);
        Assert.Contains(info.Modules, module => module.Name == "Configuration");
        Assert.Contains(info.Modules, module => module.Name == "Compatibility.Nacos");
    }

    [Fact]
    public async Task Openapi_document_describes_the_management_api()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var document = await response.Content.ReadAsStringAsync();
        Assert.Contains("/api/v1/platform/info", document);
        Assert.Contains("/api/v1/config/scopes", document);
    }
}
