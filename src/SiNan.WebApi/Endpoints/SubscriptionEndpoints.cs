using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SiNan.Application.Abstractions;
using SiNan.Application.Authorization;
using SiNan.Domain.Governance;
using SiNan.WebApi.Auditing;
using SiNan.WebApi.Authentication;

namespace SiNan.WebApi.Endpoints;

public static class SubscriptionEndpoints
{
    /// <summary>
    /// Exposes the live connection-bound subscription snapshot (debts 32/38).
    /// Data is in-memory per node; in a multi-node deployment each node reports
    /// only its own active connections.
    /// </summary>
    public static IEndpointRouteBuilder MapSubscriptionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/registry/subscriptions");

        group.MapGet("/", (ISubscriptionSnapshotProvider provider) => Results.Ok(provider.GetSnapshot()))
            .WithAudit("registry.subscription.list", "service")
            .RequireRegistryPermission(PermissionCodes.RegistryView, GrantAction.View);

        return endpoints;
    }
}
