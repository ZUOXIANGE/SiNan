using Microsoft.AspNetCore.Http;
using SiNan.Application.Abstractions;
using SiNan.Application.Authorization;
using SiNan.Domain.Governance;

namespace SiNan.WebApi.Authentication;

/// <summary>
/// Enforces configuration permissions. A request passes when the caller holds the
/// global permission code, or when a resource grant covers the scope's resource
/// (application for Apollo scopes, namespace for Nacos scopes) and action.
/// </summary>
internal sealed class RequireConfigPermissionFilter(string permissionCode, GrantAction action) : IEndpointFilter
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
            && Guid.TryParse(raw?.ToString(), out var scopeId))
        {
            var store = services.GetRequiredService<IConfigStore>();
            var scope = await store.FindScopeNoTrackingAsync(scopeId, httpContext.RequestAborted);

            if (scope is not null)
            {
                var (resourceType, resourceId) = scope.GetAuthorizationResource();
                request = new AuthorizationRequest(
                    currentUser.UserId.Value,
                    permissionCode,
                    resourceType,
                    resourceId,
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

internal static class ConfigPermissionEndpointExtensions
{
    public static RouteHandlerBuilder RequireConfigPermission(
        this RouteHandlerBuilder builder,
        string permissionCode,
        GrantAction action) =>
        builder.AddEndpointFilter(new RequireConfigPermissionFilter(permissionCode, action));
}
