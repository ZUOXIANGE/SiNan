using SiNan.Domain.Primitives;

namespace SiNan.Domain.Governance;

public enum ApprovalStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Executed = 3,
    Failed = 4
}

/// <summary>Operations that may require an approval before they are executed.</summary>
public enum ApprovalOperation
{
    UpdateConfig = 0,
    PublishConfig = 1,
    RollbackConfig = 2,
    RegisterInstance = 3,
    DeregisterInstance = 4
}

/// <summary>One approval decision in a potentially multi-step approval chain.</summary>
public sealed record ApprovalDecision(
    Guid ApproverId,
    string ApproverName,
    string? Comment,
    DateTimeOffset DecidedAt);

/// <summary>
/// A request to perform a risky operation. The operation is only executed after
/// the configured number of distinct approvers (at least one, none of them the
/// requester) have approved it, so an automated caller (for example an AI agent
/// through MCP) can never change production state on its own.
/// </summary>
public sealed class ApprovalRequest : AggregateRoot<Guid>
{
    public const int MinRequiredApprovals = 1;
    public const int MaxRequiredApprovals = 5;

    private ApprovalRequest()
        : base(Guid.Empty)
    {
    }

    public ApprovalRequest(
        Guid id,
        ApprovalOperation operation,
        ResourceType resourceType,
        string resourceId,
        string payloadJson,
        Guid requestedBy,
        string requestedByName,
        string reason,
        DateTimeOffset now,
        int requiredApprovals = MinRequiredApprovals)
        : base(id)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            throw new DomainException("approval.payload_required", "The operation payload is required.");
        }

        if (requiredApprovals is < MinRequiredApprovals or > MaxRequiredApprovals)
        {
            throw new DomainException(
                "approval.invalid_required_approvals",
                $"Required approvals must be between {MinRequiredApprovals} and {MaxRequiredApprovals}.");
        }

        Operation = operation;
        ResourceType = resourceType;
        ResourceId = string.IsNullOrWhiteSpace(resourceId) ? "*" : resourceId.Trim();
        PayloadJson = payloadJson;
        RequestedBy = requestedBy;
        RequestedByName = requestedByName;
        Reason = reason;
        RequiredApprovals = requiredApprovals;
        Status = ApprovalStatus.Pending;
        CreatedAt = now;
    }

    public ApprovalOperation Operation { get; private set; }

    public ResourceType ResourceType { get; private set; }

    public string ResourceId { get; private set; } = "*";

    public string PayloadJson { get; private set; } = string.Empty;

    public Guid RequestedBy { get; private set; }

    public string RequestedByName { get; private set; } = string.Empty;

    public string Reason { get; private set; } = string.Empty;

    public int RequiredApprovals { get; private set; } = MinRequiredApprovals;

    public List<ApprovalDecision> Decisions { get; private set; } = [];

    public ApprovalStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? DecidedBy { get; private set; }

    public string? DecidedByName { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public string? DecisionComment { get; private set; }

    public string? ResultJson { get; private set; }

    public bool IsPending => Status == ApprovalStatus.Pending;

    public void Approve(Guid approverId, string approverName, string? comment, DateTimeOffset now)
    {
        EnsurePending();

        if (approverId == RequestedBy)
        {
            throw new DomainException(
                "approval.self_approval",
                "The requester may not approve their own request.");
        }

        if (Decisions.Any(decision => decision.ApproverId == approverId))
        {
            throw new DomainException(
                "approval.duplicate_approver",
                "Each approver may decide a request only once.");
        }

        Decisions.Add(new ApprovalDecision(approverId, approverName, comment, now));

        if (Decisions.Count < RequiredApprovals)
        {
            return;
        }

        Status = ApprovalStatus.Approved;
        DecidedBy = approverId;
        DecidedByName = approverName;
        DecidedAt = now;
        DecisionComment = comment;
    }

    public void Reject(Guid approverId, string approverName, string? comment, DateTimeOffset now)
    {
        EnsurePending();

        if (Decisions.Any(decision => decision.ApproverId == approverId))
        {
            throw new DomainException(
                "approval.duplicate_approver",
                "Each approver may decide a request only once.");
        }

        Decisions.Add(new ApprovalDecision(approverId, approverName, comment, now));
        Status = ApprovalStatus.Rejected;
        DecidedBy = approverId;
        DecidedByName = approverName;
        DecidedAt = now;
        DecisionComment = comment;
    }

    public void MarkExecuted(string resultJson, DateTimeOffset now)
    {
        if (Status != ApprovalStatus.Approved)
        {
            throw new DomainException("approval.not_approved", "Only an approved request can be executed.");
        }

        Status = ApprovalStatus.Executed;
        ResultJson = resultJson;
        DecidedAt ??= now;
    }

    public void MarkFailed(string error, DateTimeOffset now)
    {
        if (Status != ApprovalStatus.Approved)
        {
            throw new DomainException("approval.not_approved", "Only an approved request can be executed.");
        }

        Status = ApprovalStatus.Failed;
        ResultJson = error;
        DecidedAt ??= now;
    }

    private void EnsurePending()
    {
        if (Status != ApprovalStatus.Pending)
        {
            throw new DomainException("approval.not_pending", "The request has already been decided.");
        }
    }
}
