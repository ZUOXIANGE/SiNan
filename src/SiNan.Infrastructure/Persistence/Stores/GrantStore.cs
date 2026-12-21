using Microsoft.EntityFrameworkCore;
using SiNan.Application.Abstractions;
using SiNan.Domain.Governance;

namespace SiNan.Infrastructure.Persistence.Stores;

internal sealed class GrantStore(SiNanDbContext dbContext) : IGrantStore
{
    public async Task<IReadOnlyList<ResourceGrant>> ListAsync(CancellationToken cancellationToken = default) =>
        await dbContext.ResourceGrants.OrderBy(grant => grant.CreatedAt).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ResourceGrant>> ListForSubjectsAsync(
        IReadOnlyCollection<(GrantSubjectType SubjectType, Guid SubjectId)> subjects,
        CancellationToken cancellationToken = default)
    {
        if (subjects.Count == 0)
        {
            return [];
        }

        var userIds = subjects
            .Where(subject => subject.SubjectType == GrantSubjectType.User)
            .Select(subject => subject.SubjectId)
            .ToArray();

        var roleIds = subjects
            .Where(subject => subject.SubjectType == GrantSubjectType.Role)
            .Select(subject => subject.SubjectId)
            .ToArray();

        return await dbContext.ResourceGrants
            .Where(grant =>
                (grant.SubjectType == GrantSubjectType.User && userIds.Contains(grant.SubjectId)) ||
                (grant.SubjectType == GrantSubjectType.Role && roleIds.Contains(grant.SubjectId)))
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(ResourceGrant grant, CancellationToken cancellationToken = default) =>
        await dbContext.ResourceGrants.AddAsync(grant, cancellationToken);

    public async Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var grant = await dbContext.ResourceGrants.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (grant is null)
        {
            return false;
        }

        dbContext.ResourceGrants.Remove(grant);
        return true;
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
