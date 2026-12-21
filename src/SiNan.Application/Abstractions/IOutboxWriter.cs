using SiNan.Shared.Events;

namespace SiNan.Application.Abstractions;

/// <summary>
/// Writes integration events to the transactional outbox so that they are
/// delivered at least once after the owning transaction commits.
/// </summary>
public interface IOutboxWriter
{
    Task EnqueueAsync(SiNanEvent integrationEvent, CancellationToken cancellationToken = default);
}
