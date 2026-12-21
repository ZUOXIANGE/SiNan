using SiNan.Domain.Governance;

namespace SiNan.Application.Abstractions;

public interface IGrantStore
{
    Task<IReadOnlyList<ResourceGrant>> ListAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ResourceGrant>> ListForSubjectsAsync(
        IReadOnlyCollection<(GrantSubjectType SubjectType, Guid SubjectId)> subjects,
        CancellationToken cancellationToken = default);

    Task AddAsync(ResourceGrant grant, CancellationToken cancellationToken = default);

    Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
