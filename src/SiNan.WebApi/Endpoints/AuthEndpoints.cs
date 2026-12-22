using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SiNan.Application.Abstractions;
using SiNan.Application.Authorization;
using SiNan.Application.Identity;
using SiNan.WebApi.Auditing;
using SiNan.WebApi.Validation;

namespace SiNan.WebApi.Endpoints;

public sealed record BootstrapRequest(string Username, string Password, string? DisplayName, string? Email);

public sealed record LoginRequest(string Username, string Password);

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/auth");

        group.MapPost("/bootstrap", async (
                BootstrapRequest request,
                IdentityService identity,
                CancellationToken cancellationToken) =>
            {
                var result = await identity.BootstrapAsync(
                    request.Username,
                    request.Password,
                    request.DisplayName,
                    request.Email,
                    cancellationToken);

                return result.ToHttpResult(userId => Results.Created($"/api/v1/users/{userId}", new { userId }));
            })
            .AllowAnonymous()
            .WithAudit("identity.bootstrap", "user")
            .WithValidation<BootstrapRequest>();

        // The response shape matches the Nacos 3.3 login response so that clients
        // can be migrated without changes (ADR-0008).
        group.MapPost("/login", async (
                LoginRequest request,
                IdentityService identity,
                CancellationToken cancellationToken) =>
            {
                var result = await identity.LoginAsync(request.Username, request.Password, cancellationToken);

                return result.ToHttpResult(login => Results.Ok(new
                {
                    accessToken = login.AccessToken,
                    tokenTtl = login.TokenTtl,
                    globalAdmin = login.GlobalAdmin,
                    username = login.Username
                }));
            })
            .AllowAnonymous()
            .WithAudit("identity.login", "user")
            .WithValidation<LoginRequest>();

        group.MapGet("/me", async (
                ICurrentUser currentUser,
                AuthorizationEvaluator evaluator,
                CancellationToken cancellationToken) =>
            {
                if (currentUser.UserId is null)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status401Unauthorized,
                        title: "unauthenticated",
                        detail: "Authentication is required.");
                }

                var permissions = await evaluator.GetPermissionsAsync(currentUser.UserId.Value, cancellationToken);
                var globalAdmin = await evaluator.IsSuperAdminAsync(currentUser.UserId.Value, cancellationToken);

                return Results.Ok(new
                {
                    userId = currentUser.UserId,
                    username = currentUser.Username,
                    globalAdmin,
                    roles = currentUser.Roles,
                    permissions
                });
            })
            .RequireAuthorization();

        return endpoints;
    }
}
