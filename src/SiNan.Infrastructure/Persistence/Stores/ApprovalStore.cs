using Microsoft.EntityFrameworkCore;
using SiNan.Application.Abstractions;
using SiNan.Domain.Governance;

namespace SiNan.Infrastructure.Persistence.Stores;

internal sealed class ApprovalStore(SiNanDbContext dbContext) : IApprovalStore
{
    public Task<ApprovalRequest?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.ApprovalRequests.FirstOrDefaultAsync(request => request.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ApprovalRequest>> ListAsync(
        ApprovalStatus? status,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.ApprovalRequests.AsQueryable();

        if (status is not null)
        {
            query = query.Where(request => request.Status == status);
        }

        return await query.OrderByDescending(request => request.CreatedAt).ToListAsync(cancellationToken);
    }

    public async Task AddAsync(ApprovalRequest request, CancellationToken cancellationToken = default) =>
        await dbContext.ApprovalRequests.AddAsync(request, cancellationToken);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
