using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SiNan.Application.Abstractions;
using SiNan.Application.Authorization;
using SiNan.Application.Configuration;
using SiNan.Application.Registry;

namespace SiNan.WebApi.Endpoints;

/// <summary>
/// Portal overview. Every section is only populated when the caller may view the
/// corresponding domain, so the page never leaks counts a viewer is not allowed
/// to see.
/// </summary>
public static class OverviewEndpoints
{
    public static IEndpointRouteBuilder MapOverviewEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/overview");

        group.MapGet("/", async (
                ICurrentUser currentUser,
                AuthorizationEvaluator evaluator,
                ConfigService configuration,
                RegistryService registry,
                IRecentInstanceActivity activity,
                HealthCheckService health,
                CancellationToken cancellationToken) =>
            {
                if (currentUser.UserId is null)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status401Unauthorized,
                        title: "unauthenticated",
                        detail: "Authentication is required.");
                }

                var isAdmin = await evaluator.IsSuperAdminAsync(currentUser.UserId.Value, cancellationToken);
                var permissions = await evaluator.GetPermissionsAsync(currentUser.UserId.Value, cancellationToken);

                bool Can(string code) => isAdmin || permissions.Contains(code);

                var canConfig = Can(PermissionCodes.ConfigView);
                var canRegistry = Can(PermissionCodes.RegistryView);

                var scopes = canConfig
                    ? await configuration.ListScopesAsync(cancellationToken)
                    : [];
                var itemCount = canConfig ? await configuration.CountItemsAsync(cancellationToken) : 0;
                var services = canRegistry
                    ? await registry.ListServicesAsync(null, cancellationToken)
                    : [];
                var instances = canRegistry
                    ? await registry.CountInstancesAsync(cancellationToken)
                    : new InstanceCounts(0, 0);

                var report = await health.CheckHealthAsync(cancellationToken);

                return Results.Ok(new
                {
                    sections = new { configuration = canConfig, registry = canRegistry },
                    counts = new
                    {
                        configScopes = scopes.Count,
                        configItems = itemCount,
                        services = services.Count,
                        instancesOnline = instances.Online,
                        instancesOffline = instances.Offline
                    },
                    recentConfigChanges = canConfig
                        ? await configuration.ListRecentChangesAsync(10, cancellationToken)
                        : Array.Empty<RecentConfigChange>(),
                    recentServiceChanges = canRegistry
                        ? activity.GetRecent(10)
                        : Array.Empty<InstanceActivityEntry>(),
                    health = new
                    {
                        status = report.Status.ToString(),
                        checks = report.Entries.Select(entry => new
                        {
                            name = entry.Key,
                            status = entry.Value.Status.ToString(),
                            description = entry.Value.Description
                        })
                    }
                });
            })
            .RequireAuthorization();

        return endpoints;
    }
}
