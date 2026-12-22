using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SiNan.Application.Authorization;
using SiNan.Application.Identity;
using SiNan.WebApi.Auditing;
using SiNan.WebApi.Authentication;
using SiNan.WebApi.Validation;

namespace SiNan.WebApi.Endpoints;

public sealed record CreateUserRequest(string Username, string Password, string? DisplayName, string? Email);

public sealed record SetUserRolesRequest(IReadOnlyList<Guid> RoleIds);

public sealed record CreateRoleRequest(string Name, string Description, IReadOnlyList<string> Permissions);

public sealed record GrantRolePermissionsRequest(IReadOnlyList<string> Permissions);

public sealed record CreateAccessKeyRequest(string Description);

public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var users = endpoints.MapGroup("/api/v1/users");

        users.MapGet("/", async (IdentityService identity, CancellationToken cancellationToken) =>
                Results.Ok(await identity.ListUsersAsync(cancellationToken)))
            .WithAudit("identity.user.list", "user")
            .RequirePermission(PermissionCodes.IdentityView);

        users.MapPost("/", async (
                CreateUserRequest request,
                IdentityService identity,
                CancellationToken cancellationToken) =>
            {
                var result = await identity.CreateUserAsync(
                    request.Username,
                    request.Password,
                    request.DisplayName,
                    request.Email,
                    cancellationToken);

                return result.ToHttpResult(userId => Results.Created($"/api/v1/users/{userId}", new { userId }));
            })
            .WithAudit("identity.user.create", "user")
            .RequirePermission(PermissionCodes.IdentityManage)
            .WithValidation<CreateUserRequest>();

        users.MapPut("/{id:guid}/roles", async (
                Guid id,
                SetUserRolesRequest request,
                IdentityService identity,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var result = await identity.SetUserRolesAsync(id, request.RoleIds, cancellationToken);
                httpContext.Items[AuditEndpointFilter.AfterItemKey] =
                    System.Text.Json.JsonSerializer.Serialize(new { roleIds = request.RoleIds });

                return result.ToHttpResult();
            })
            .WithAudit("identity.user.set_roles", "user")
            .RequirePermission(PermissionCodes.IdentityManage)
            .WithValidation<SetUserRolesRequest>();

        users.MapPost("/{id:guid}/access-keys", async (
                Guid id,
                CreateAccessKeyRequest request,
                IdentityService identity,
                CancellationToken cancellationToken) =>
            {
                var result = await identity.CreateAccessKeyAsync(id, request.Description, cancellationToken);
                return result.ToHttpResult(created => Results.Created(
                    $"/api/v1/users/{id}/access-keys/{created.Id}",
                    created));
            })
            .WithAudit("identity.access_key.create", "access_key")
            .RequirePermission(PermissionCodes.IdentityManage)
            .WithValidation<CreateAccessKeyRequest>();

        var roles = endpoints.MapGroup("/api/v1/roles");

        roles.MapGet("/", async (IdentityService identity, CancellationToken cancellationToken) =>
                Results.Ok(await identity.ListRolesAsync(cancellationToken)))
            .WithAudit("identity.role.list", "role")
            .RequirePermission(PermissionCodes.IdentityView);

        roles.MapPost("/", async (
                CreateRoleRequest request,
                IdentityService identity,
                CancellationToken cancellationToken) =>
            {
                var result = await identity.CreateRoleAsync(
                    request.Name,
                    request.Description,
                    request.Permissions,
                    cancellationToken);

                return result.ToHttpResult(roleId => Results.Created($"/api/v1/roles/{roleId}", new { roleId }));
            })
            .WithAudit("identity.role.create", "role")
            .RequirePermission(PermissionCodes.IdentityManage)
            .WithValidation<CreateRoleRequest>();

        roles.MapPost("/{id:guid}/permissions", async (
                Guid id,
                GrantRolePermissionsRequest request,
                IdentityService identity,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                var result = await identity.GrantRolePermissionsAsync(id, request.Permissions, cancellationToken);
                httpContext.Items[AuditEndpointFilter.AfterItemKey] =
                    System.Text.Json.JsonSerializer.Serialize(new { permissions = request.Permissions });

                return result.ToHttpResult();
            })
            .WithAudit("identity.role.grant_permissions", "role")
            .RequirePermission(PermissionCodes.IdentityManage)
            .WithValidation<GrantRolePermissionsRequest>();

        return endpoints;
    }
}
