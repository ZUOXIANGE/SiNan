using SiNan.Application.Abstractions;
using SiNan.Infrastructure.Persistence;
using SiNan.Infrastructure.Persistence.Entities;
using SiNan.Shared.Events;

namespace SiNan.Infrastructure.Outbox;

internal sealed class OutboxWriter(SiNanDbContext dbContext, TimeProvider timeProvider) : IOutboxWriter
{
    public async Task EnqueueAsync(SiNanEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        var message = OutboxMessage.Create(integrationEvent, timeProvider.GetUtcNow());
        dbContext.OutboxMessages.Add(message);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
