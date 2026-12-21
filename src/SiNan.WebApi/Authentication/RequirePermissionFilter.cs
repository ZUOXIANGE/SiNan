using Microsoft.AspNetCore.Http;
using SiNan.Application.Abstractions;
using SiNan.Application.Authorization;

namespace SiNan.WebApi.Authentication;

/// <summary>
/// Endpoint filter that enforces authentication and a global permission code.
/// Unauthenticated requests are rejected with 401, authenticated requests without
/// the permission with 403. The decision is always evaluated server side so that
/// revocation takes effect immediately.
/// </summary>
internal sealed class RequirePermissionFilter(string permissionCode) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var currentUser = context.HttpContext.RequestServices.GetRequiredService<ICurrentUser>();

        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "unauthenticated",
                detail: "Authentication is required.");
        }

        var evaluator = context.HttpContext.RequestServices.GetRequiredService<AuthorizationEvaluator>();
        var decision = await evaluator.EvaluateAsync(
            new AuthorizationRequest(currentUser.UserId.Value, permissionCode),
            context.HttpContext.RequestAborted);

        if (!decision.Allowed)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "forbidden",
                detail: $"Permission '{permissionCode}' is required ({decision.Reason}).");
        }

        return await next(context);
    }
}

internal static class PermissionEndpointExtensions
{
    public static RouteHandlerBuilder RequirePermission(this RouteHandlerBuilder builder, string permissionCode) =>
        builder.AddEndpointFilter(new RequirePermissionFilter(permissionCode));
}
