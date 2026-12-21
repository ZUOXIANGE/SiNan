using Microsoft.Extensions.Logging;
using SiNan.Application.Abstractions;
using SiNan.Shared.Events;

namespace SiNan.Infrastructure.Outbox;

/// <summary>
/// Used when the database is disabled (tests and local experiments). Events are
/// logged instead of persisted, which keeps hosts runnable without PostgreSQL.
/// </summary>
internal sealed class NullOutboxWriter(ILogger<NullOutboxWriter> logger) : IOutboxWriter
{
    public Task EnqueueAsync(SiNanEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        logger.LogDebug(
            "Outbox disabled; dropping event {EventType} for {ResourceId}.",
            integrationEvent.EventType,
            integrationEvent.ResourceId);

        return Task.CompletedTask;
    }
}
