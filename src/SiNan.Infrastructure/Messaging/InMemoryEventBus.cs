using Microsoft.Extensions.Logging;
using SiNan.Application.Abstractions;
using SiNan.Shared.Events;

namespace SiNan.Infrastructure.Messaging;

/// <summary>
/// Single node fallback used when Redis is disabled. Events are logged only;
/// cross node propagation requires Redis.
/// </summary>
internal sealed class InMemoryEventBus(ILogger<InMemoryEventBus> logger) : IEventBus
{
    public Task PublishAsync(SiNanEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        logger.LogDebug(
            "Event bus is in-process; event {EventType} for {ResourceId} was not propagated.",
            integrationEvent.EventType,
            integrationEvent.ResourceId);

        return Task.CompletedTask;
    }
}
