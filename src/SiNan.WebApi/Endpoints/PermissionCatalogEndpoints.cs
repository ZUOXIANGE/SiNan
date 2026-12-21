using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SiNan.Application.Authorization;

namespace SiNan.WebApi.Endpoints;

/// <summary>
/// The code owned permission catalog. The portal uses it to render the role
/// editor, so it never has to hard code permission codes.
/// </summary>
public static class PermissionCatalogEndpoints
{
    public static IEndpointRouteBuilder MapPermissionCatalogEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/permissions");

        group.MapGet("/", () => Results.Ok(PermissionCodes.Catalog))
            .RequireAuthorization();

        return endpoints;
    }
}
