using SiNan.Application.Abstractions;
using SiNan.Domain.Governance;
using SiNan.Domain.Primitives;
using SiNan.Shared.Diagnostics;
using SiNan.Shared.Results;

namespace SiNan.Application.Governance;

public sealed record ApprovalSummary(
    Guid Id,
    ApprovalOperation Operation,
    ResourceType ResourceType,
    string ResourceId,
    ApprovalStatus Status,
    Guid RequestedBy,
    string RequestedByName,
    string Reason,
    string PayloadJson,
    int RequiredApprovals,
    IReadOnlyList<ApprovalDecision> Decisions,
    DateTimeOffset CreatedAt,
    Guid? DecidedBy,
    string? DecidedByName,
    DateTimeOffset? DecidedAt,
    string? DecisionComment,
    string? ResultJson);

/// <summary>
/// Approval requests for risky operations. A request can only be decided once and
/// the requester may never approve their own request.
/// </summary>
public sealed class ApprovalService(IApprovalStore store, TimeProvider timeProvider)
{
    public Task<Result<Guid>> CreateAsync(
        ApprovalOperation operation,
        ResourceType resourceType,
        string resourceId,
        string payloadJson,
        Guid requestedBy,
        string requestedByName,
        string reason,
        int requiredApprovals = 1,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "approval.create",
            () => CreateCoreAsync(operation, resourceType, resourceId, payloadJson, requestedBy, requestedByName, reason, requiredApprovals, cancellationToken),
            ("approval.operation", operation.ToString()),
            ("approval.resource_type", resourceType.ToString()),
            ("approval.resource_id", resourceId));

    private async Task<Result<Guid>> CreateCoreAsync(
        ApprovalOperation operation,
        ResourceType resourceType,
        string resourceId,
        string payloadJson,
        Guid requestedBy,
        string requestedByName,
        string reason,
        int requiredApprovals,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var request = new ApprovalRequest(
                Guid.NewGuid(),
                operation,
                resourceType,
                resourceId,
                payloadJson,
                requestedBy,
                requestedByName,
                reason,
                timeProvider.GetUtcNow(),
                requiredApprovals);

            await store.AddAsync(request, cancellationToken);
            await store.SaveChangesAsync(cancellationToken);

            return Result<Guid>.Success(request.Id);
        }
        catch (DomainException exception)
        {
            return Result<Guid>.Failure(Error.Validation(exception.Code, exception.Message));
        }
    }

    public async Task<IReadOnlyList<ApprovalSummary>> ListAsync(
        ApprovalStatus? status,
        CancellationToken cancellationToken = default)
    {
        var requests = await store.ListAsync(status, cancellationToken);
        return requests.Select(ToSummary).ToArray();
    }

    public async Task<Result<ApprovalSummary>> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var request = await store.FindAsync(id, cancellationToken);
        return request is null
            ? Result<ApprovalSummary>.Failure(Error.NotFound("approval.not_found", "The approval request does not exist."))
            : Result<ApprovalSummary>.Success(ToSummary(request));
    }

    public Task<Result<ApprovalSummary>> ApproveAsync(
        Guid id,
        Guid approverId,
        string approverName,
        string? comment,
        CancellationToken cancellationToken = default) =>
        DecideAsync(id, (request, now) => request.Approve(approverId, approverName, comment, now), cancellationToken);

    public Task<Result<ApprovalSummary>> RejectAsync(
        Guid id,
        Guid approverId,
        string approverName,
        string? comment,
        CancellationToken cancellationToken = default) =>
        DecideAsync(id, (request, now) => request.Reject(approverId, approverName, comment, now), cancellationToken);

    public async Task<Result<ApprovalSummary>> MarkExecutedAsync(
        Guid id,
        string resultJson,
        CancellationToken cancellationToken = default)
    {
        var request = await store.FindAsync(id, cancellationToken);
        if (request is null)
        {
            return Result<ApprovalSummary>.Failure(Error.NotFound("approval.not_found", "The approval request does not exist."));
        }

        try
        {
            request.MarkExecuted(resultJson, timeProvider.GetUtcNow());
        }
        catch (DomainException exception)
        {
            return Result<ApprovalSummary>.Failure(Error.Conflict(exception.Code, exception.Message));
        }

        await store.SaveChangesAsync(cancellationToken);
        return Result<ApprovalSummary>.Success(ToSummary(request));
    }

    public async Task<Result<ApprovalSummary>> MarkFailedAsync(
        Guid id,
        string error,
        CancellationToken cancellationToken = default)
    {
        var request = await store.FindAsync(id, cancellationToken);
        if (request is null)
        {
            return Result<ApprovalSummary>.Failure(Error.NotFound("approval.not_found", "The approval request does not exist."));
        }

        try
        {
            request.MarkFailed(error, timeProvider.GetUtcNow());
        }
        catch (DomainException exception)
        {
            return Result<ApprovalSummary>.Failure(Error.Conflict(exception.Code, exception.Message));
        }

        await store.SaveChangesAsync(cancellationToken);
        return Result<ApprovalSummary>.Success(ToSummary(request));
    }

    public static ApprovalSummary ToSummary(ApprovalRequest request) => new(
        request.Id,
        request.Operation,
        request.ResourceType,
        request.ResourceId,
        request.Status,
        request.RequestedBy,
        request.RequestedByName,
        request.Reason,
        request.PayloadJson,
        request.RequiredApprovals,
        request.Decisions.ToArray(),
        request.CreatedAt,
        request.DecidedBy,
        request.DecidedByName,
        request.DecidedAt,
        request.DecisionComment,
        request.ResultJson);

    private Task<Result<ApprovalSummary>> DecideAsync(
        Guid id,
        Action<ApprovalRequest, DateTimeOffset> decide,
        CancellationToken cancellationToken) =>
        SiNanActivities.TraceResultAsync(
            "approval.decide",
            () => DecideCoreAsync(id, decide, cancellationToken),
            ("approval.id", id));

    private async Task<Result<ApprovalSummary>> DecideCoreAsync(
        Guid id,
        Action<ApprovalRequest, DateTimeOffset> decide,
        CancellationToken cancellationToken)
    {
        var request = await store.FindAsync(id, cancellationToken);
        if (request is null)
        {
            return Result<ApprovalSummary>.Failure(Error.NotFound("approval.not_found", "The approval request does not exist."));
        }

        try
        {
            decide(request, timeProvider.GetUtcNow());
        }
        catch (DomainException exception)
        {
            return Result<ApprovalSummary>.Failure(Error.Conflict(exception.Code, exception.Message));
        }

        await store.SaveChangesAsync(cancellationToken);
        return Result<ApprovalSummary>.Success(ToSummary(request));
    }
}
