using SiNan.Domain.Primitives;

namespace SiNan.Domain.Configuration;

/// <summary>
/// Append only record of every publish, rollback and gray operation.
/// </summary>
public sealed class ConfigReleaseHistory : Entity<Guid>
{
    private ConfigReleaseHistory()
        : base(Guid.Empty)
    {
    }

    public ConfigReleaseHistory(
        Guid id,
        Guid scopeId,
        Guid releaseId,
        Guid? previousReleaseId,
        ReleaseOperation operation,
        string operationContext,
        string @operator,
        DateTimeOffset now)
        : base(id)
    {
        ScopeId = scopeId;
        ReleaseId = releaseId;
        PreviousReleaseId = previousReleaseId;
        Operation = operation;
        OperationContext = operationContext ?? "{}";
        Operator = @operator;
        OccurredAt = now;
    }

    public Guid ScopeId { get; private set; }

    public Guid ReleaseId { get; private set; }

    public Guid? PreviousReleaseId { get; private set; }

    public ReleaseOperation Operation { get; private set; }

    public string OperationContext { get; private set; } = "{}";

    public string Operator { get; private set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; private set; }
}
