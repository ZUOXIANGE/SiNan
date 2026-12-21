using Microsoft.AspNetCore.Http;
using SiNan.Application.Abstractions;
using SiNan.Application.Authorization;
using SiNan.Domain.Governance;

namespace SiNan.WebApi.Authentication;

/// <summary>
/// Enforces registry permissions. A request passes when the caller holds the
/// global permission code, or when a resource grant covers the service's
/// namespace and action.
/// </summary>
internal sealed class RequireRegistryPermissionFilter(string permissionCode, GrantAction action) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        var services = httpContext.RequestServices;
        var currentUser = services.GetRequiredService<ICurrentUser>();

        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "unauthenticated",
                detail: "Authentication is required.");
        }

        var evaluator = services.GetRequiredService<AuthorizationEvaluator>();
        var request = new AuthorizationRequest(currentUser.UserId.Value, permissionCode);

        if (httpContext.Request.RouteValues.TryGetValue("id", out var raw)
            && Guid.TryParse(raw?.ToString(), out var serviceId))
        {
            var store = services.GetRequiredService<IServiceStore>();
            var service = await store.FindServiceAsync(serviceId, httpContext.RequestAborted);

            if (service is not null)
            {
                request = new AuthorizationRequest(
                    currentUser.UserId.Value,
                    permissionCode,
                    ResourceType.Namespace,
                    service.NamespaceId,
                    action);
            }
        }

        var decision = await evaluator.EvaluateAsync(request, httpContext.RequestAborted);

        if (!decision.Allowed)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "forbidden",
                detail: $"Permission '{permissionCode}' or a matching resource grant is required ({decision.Reason}).");
        }

        return await next(context);
    }
}

internal static class RegistryPermissionEndpointExtensions
{
    public static RouteHandlerBuilder RequireRegistryPermission(
        this RouteHandlerBuilder builder,
        string permissionCode,
        GrantAction action) =>
        builder.AddEndpointFilter(new RequireRegistryPermissionFilter(permissionCode, action));
}
