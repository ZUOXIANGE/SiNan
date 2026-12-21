using SiNan.Application.Abstractions;
using SiNan.Domain.Audit;

namespace SiNan.Application.Audit;

/// <summary>
/// Read side of the audit trail. Audit rows are append only; this service never
/// updates or deletes them.
/// </summary>
public sealed class AuditService(IAuditStore auditStore)
{
    public Task<IReadOnlyList<AuditEntry>> QueryAsync(
        AuditQuery query,
        CancellationToken cancellationToken = default) => auditStore.QueryAsync(query, cancellationToken);
}
