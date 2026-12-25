using Microsoft.EntityFrameworkCore;
using SiNan.Infrastructure.Persistence;
using SiNan.Infrastructure.Persistence.Entities;

namespace SiNan.Infrastructure.Registry;

internal sealed class PostgresEphemeralSnapshotStore(SiNanDbContext dbContext) : IEphemeralSnapshotStore
{
    public async Task SaveAsync(
        IReadOnlyList<EphemeralSnapshotRecord> records,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.EphemeralInstanceSnapshots.ExecuteDeleteAsync(cancellationToken);

        if (records.Count > 0)
        {
            dbContext.EphemeralInstanceSnapshots.AddRange(records.Select(record => new EphemeralInstanceSnapshot
            {
                ServiceKey = record.ServiceKey,
                InstanceId = record.InstanceId,
                Payload = record.Payload,
                ExpiresAtUnixMs = record.ExpiresAtUnixMs,
                UpdatedAt = DateTimeOffset.UtcNow
            }));

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EphemeralSnapshotRecord>> LoadLiveAsync(
        long nowUnixMs,
        CancellationToken cancellationToken = default)
    {
        var rows = await dbContext.EphemeralInstanceSnapshots
            .AsNoTracking()
            .Where(snapshot => snapshot.ExpiresAtUnixMs > nowUnixMs)
            .ToListAsync(cancellationToken);

        return rows.Select(row => new EphemeralSnapshotRecord(
            row.ServiceKey,
            row.InstanceId,
            row.Payload,
            row.ExpiresAtUnixMs)).ToArray();
    }
}
