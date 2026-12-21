using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SiNan.Shared.Modules;
using SiNan.WebApi.Composition;

namespace SiNan.WebApi.Endpoints;

public sealed record PlatformInfo(string Name, string Version, IReadOnlyList<ModuleInfo> Modules);

public static class PlatformEndpoints
{
    public static IEndpointRouteBuilder MapPlatformEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/platform");

        group.MapGet("/info", () => Results.Ok(new PlatformInfo(
            "SiNan",
            typeof(PlatformEndpoints).Assembly.GetName().Version?.ToString() ?? "0.0.0",
            ModuleRegistration.Modules)));

        return endpoints;
    }
}
