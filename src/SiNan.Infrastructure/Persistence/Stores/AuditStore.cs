using Microsoft.EntityFrameworkCore;
using SiNan.Application.Abstractions;
using SiNan.Domain.Audit;

namespace SiNan.Infrastructure.Persistence.Stores;

internal sealed class AuditStore(SiNanDbContext dbContext) : IAuditStore
{
    public async Task<IReadOnlyList<AuditEntry>> QueryAsync(
        AuditQuery query,
        CancellationToken cancellationToken = default)
    {
        var entries = dbContext.AuditEntries.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.OperationType))
        {
            entries = entries.Where(entry => entry.OperationType == query.OperationType);
        }

        if (!string.IsNullOrWhiteSpace(query.ResourceType))
        {
            entries = entries.Where(entry => entry.ResourceType == query.ResourceType);
        }

        if (!string.IsNullOrWhiteSpace(query.ResourceId))
        {
            entries = entries.Where(entry => entry.ResourceId == query.ResourceId);
        }

        if (query.ActorId is not null)
        {
            entries = entries.Where(entry => entry.ActorId == query.ActorId);
        }

        if (query.From is not null)
        {
            entries = entries.Where(entry => entry.OccurredAt >= query.From);
        }

        if (query.To is not null)
        {
            entries = entries.Where(entry => entry.OccurredAt <= query.To);
        }

        var take = Math.Clamp(query.Take, 1, 500);
        var skip = Math.Max(query.Skip, 0);

        return await entries
            .OrderByDescending(entry => entry.OccurredAt)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(AuditEntry entry, CancellationToken cancellationToken = default) =>
        await dbContext.AuditEntries.AddAsync(entry, cancellationToken);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
