using Npgsql;
using SiNan.Application.Abstractions;
using SiNan.Infrastructure.Persistence;
using SiNan.Infrastructure.Persistence.Entities;
using SiNan.Shared.Events;
using Microsoft.EntityFrameworkCore;

namespace SiNan.Infrastructure.Outbox;

internal sealed class OutboxWriter(SiNanDbContext dbContext, TimeProvider timeProvider) : IOutboxWriter
{
    public async Task EnqueueAsync(SiNanEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        var message = OutboxMessage.Create(integrationEvent, timeProvider.GetUtcNow());
        dbContext.OutboxMessages.Add(message);

        try
        {
            // Flushing here also commits the pending domain changes, which keeps the
            // state change and its event in one transaction.
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrencyConflictException("The resource was modified concurrently.", exception);
        }
        catch (DbUpdateException exception) when (IsVersionConflict(exception))
        {
            // Two nodes allocated the same config version; let the caller reload
            // and retry inside its per-scope gate.
            throw new ConcurrencyConflictException("The resource was modified concurrently.", exception);
        }
    }

    private static bool IsVersionConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: "23505",
            ConstraintName: "IX_versions_ScopeId_Version"
        };
}
