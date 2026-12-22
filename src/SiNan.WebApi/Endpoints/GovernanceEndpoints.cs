using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SiNan.Application.Abstractions;
using SiNan.Application.Authorization;
using SiNan.Application.Governance;
using SiNan.Domain.Governance;
using SiNan.WebApi.Auditing;
using SiNan.WebApi.Authentication;
using SiNan.WebApi.Validation;

namespace SiNan.WebApi.Endpoints;

public sealed record CreateGrantRequest(
    GrantSubjectType SubjectType,
    Guid SubjectId,
    ResourceType ResourceType,
    string ResourceId,
    GrantAction Actions);

public static class GovernanceEndpoints
{
    public static IEndpointRouteBuilder MapGovernanceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/grants");

        group.MapGet("/", async (GovernanceService governance, CancellationToken cancellationToken) =>
                Results.Ok(await governance.ListGrantsAsync(cancellationToken)))
            .WithAudit("governance.grant.list", "grant")
            .RequirePermission(PermissionCodes.GovernanceView);

        group.MapPost("/", async (
                CreateGrantRequest request,
                GovernanceService governance,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            {
                var result = await governance.CreateGrantAsync(
                    request.SubjectType,
                    request.SubjectId,
                    request.ResourceType,
                    request.ResourceId,
                    request.Actions,
                    currentUser.Username ?? "unknown",
                    cancellationToken);

                return result.ToHttpResult(grantId => Results.Created($"/api/v1/grants/{grantId}", new { grantId }));
            })
            .WithAudit("governance.grant.create", "grant")
            .RequirePermission(PermissionCodes.GovernanceManage)
            .WithValidation<CreateGrantRequest>();

        group.MapDelete("/{id:guid}", async (
                Guid id,
                GovernanceService governance,
                CancellationToken cancellationToken) =>
            {
                var result = await governance.RevokeGrantAsync(id, cancellationToken);
                return result.ToHttpResult();
            })
            .WithAudit("governance.grant.revoke", "grant")
            .RequirePermission(PermissionCodes.GovernanceManage);

        return endpoints;
    }
}
