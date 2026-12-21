using SiNan.Domain.Audit;

namespace SiNan.Application.Abstractions;

public sealed record AuditQuery(
    string? OperationType,
    string? ResourceType,
    string? ResourceId,
    Guid? ActorId,
    DateTimeOffset? From,
    DateTimeOffset? To,
    int Skip,
    int Take);

public interface IAuditStore
{
    Task<IReadOnlyList<AuditEntry>> QueryAsync(AuditQuery query, CancellationToken cancellationToken = default);

    Task AddAsync(AuditEntry entry, CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
