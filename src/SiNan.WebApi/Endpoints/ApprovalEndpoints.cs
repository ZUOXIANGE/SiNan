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

public sealed record CreateApprovalRequest(
    ApprovalOperation Operation,
    ResourceType ResourceType,
    string ResourceId,
    string PayloadJson,
    string? Reason,
    int RequiredApprovals = 1);

public sealed record DecideApprovalRequest(string? Comment);

/// <summary>
/// Approval requests for risky operations. Creating a request never changes
/// state; only an approval by a second person executes the operation.
/// </summary>
public static class ApprovalEndpoints
{
    public static IEndpointRouteBuilder MapApprovalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/approvals");

        group.MapGet("/", async (
                ApprovalStatus? status,
                ApprovalService approvals,
                CancellationToken cancellationToken) =>
                Results.Ok(await approvals.ListAsync(status, cancellationToken)))
            .WithAudit("approval.list", "approval_request")
            .RequirePermission(PermissionCodes.GovernanceView);

        group.MapGet("/{id:guid}", async (
                Guid id,
                ApprovalService approvals,
                CancellationToken cancellationToken) =>
            {
                var result = await approvals.GetAsync(id, cancellationToken);
                return result.ToHttpResult(Results.Ok);
            })
            .WithAudit("approval.get", "approval_request")
            .RequirePermission(PermissionCodes.GovernanceView);

        group.MapPost("/", async (
                CreateApprovalRequest request,
                ApprovalService approvals,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            {
                if (currentUser.UserId is null)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status401Unauthorized,
                        title: "unauthenticated",
                        detail: "Authentication is required.");
                }

                var result = await approvals.CreateAsync(
                    request.Operation,
                    request.ResourceType,
                    request.ResourceId,
                    request.PayloadJson,
                    currentUser.UserId.Value,
                    currentUser.Username ?? "unknown",
                    request.Reason ?? string.Empty,
                    request.RequiredApprovals,
                    cancellationToken);

                return result.ToHttpResult(id => Results.Created($"/api/v1/approvals/{id}", new { approvalId = id }));
            })
            .WithAudit("approval.create", "approval_request")
            .RequireAuthorization()
            .WithValidation<CreateApprovalRequest>();

        group.MapPost("/{id:guid}/approve", async (
                Guid id,
                DecideApprovalRequest request,
                ApprovalService approvals,
                ApprovalExecutor executor,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            {
                if (currentUser.UserId is null)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status401Unauthorized,
                        title: "unauthenticated",
                        detail: "Authentication is required.");
                }

                var approved = await approvals.ApproveAsync(
                    id,
                    currentUser.UserId.Value,
                    currentUser.Username ?? "unknown",
                    request.Comment,
                    cancellationToken);

                if (!approved.IsSuccess)
                {
                    return approved.ToHttpResult(Results.Ok);
                }

                // Multi-step requests stay pending until every required approver
                // has decided; only the final approval executes the operation.
                if (approved.Value.Status != ApprovalStatus.Approved)
                {
                    return Results.Ok(approved.Value);
                }

                var executed = await executor.ExecuteAsync(
                    id,
                    currentUser.UserId.Value,
                    currentUser.Username ?? "unknown",
                    cancellationToken);

                return executed.ToHttpResult(Results.Ok);
            })
            .WithAudit("approval.approve", "approval_request")
            .RequirePermission(PermissionCodes.GovernanceManage)
            .WithValidation<DecideApprovalRequest>();

        group.MapPost("/{id:guid}/reject", async (
                Guid id,
                DecideApprovalRequest request,
                ApprovalService approvals,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            {
                if (currentUser.UserId is null)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status401Unauthorized,
                        title: "unauthenticated",
                        detail: "Authentication is required.");
                }

                var result = await approvals.RejectAsync(
                    id,
                    currentUser.UserId.Value,
                    currentUser.Username ?? "unknown",
                    request.Comment,
                    cancellationToken);

                return result.ToHttpResult(Results.Ok);
            })
            .WithAudit("approval.reject", "approval_request")
            .RequirePermission(PermissionCodes.GovernanceManage)
            .WithValidation<DecideApprovalRequest>();

        return endpoints;
    }
}
