using SiNan.Domain.Primitives;

namespace SiNan.Domain.Audit;

public enum AuditResult
{
    Success = 0,
    Failure = 1,
    Denied = 2
}

/// <summary>
/// Immutable audit record for a management operation. Audit rows are append only;
/// ordinary business operations must never delete or update them.
/// </summary>
public sealed class AuditEntry : Entity<Guid>
{
    private AuditEntry()
        : base(Guid.Empty)
    {
    }

    public AuditEntry(
        Guid id,
        DateTimeOffset occurredAt,
        Guid? actorId,
        string actorName,
        string operationType,
        string resourceType,
        string resourceId,
        string? beforeJson,
        string? afterJson,
        string source,
        string? traceId,
        AuditResult result,
        string? failureReason,
        string? requestMethod,
        string? requestPath)
        : base(id)
    {
        OccurredAt = occurredAt;
        ActorId = actorId;
        ActorName = actorName ?? string.Empty;
        OperationType = operationType;
        ResourceType = resourceType;
        ResourceId = resourceId ?? string.Empty;
        BeforeJson = beforeJson;
        AfterJson = afterJson;
        Source = source ?? string.Empty;
        TraceId = traceId;
        Result = result;
        FailureReason = failureReason;
        RequestMethod = requestMethod;
        RequestPath = requestPath;
    }

    public DateTimeOffset OccurredAt { get; private set; }

    public Guid? ActorId { get; private set; }

    public string ActorName { get; private set; } = string.Empty;

    public string OperationType { get; private set; } = string.Empty;

    public string ResourceType { get; private set; } = string.Empty;

    public string ResourceId { get; private set; } = string.Empty;

    public string? BeforeJson { get; private set; }

    public string? AfterJson { get; private set; }

    public string Source { get; private set; } = string.Empty;

    public string? TraceId { get; private set; }

    public AuditResult Result { get; private set; }

    public string? FailureReason { get; private set; }

    public string? RequestMethod { get; private set; }

    public string? RequestPath { get; private set; }
}
