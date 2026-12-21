using SiNan.Domain.Governance;

namespace SiNan.Application.Abstractions;

public interface IApprovalStore
{
    Task<ApprovalRequest?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ApprovalRequest>> ListAsync(
        ApprovalStatus? status,
        CancellationToken cancellationToken = default);

    Task AddAsync(ApprovalRequest request, CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
