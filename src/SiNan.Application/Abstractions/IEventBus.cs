using SiNan.Shared.Events;

namespace SiNan.Application.Abstractions;

/// <summary>
/// Publishes integration events to other nodes and to in-process subscribers.
/// Configuration and registry events must not share a channel; see ADR-0003.
/// </summary>
public interface IEventBus
{
    Task PublishAsync(SiNanEvent integrationEvent, CancellationToken cancellationToken = default);
}
