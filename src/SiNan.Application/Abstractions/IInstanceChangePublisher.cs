using SiNan.Domain.Registry;

namespace SiNan.Application.Abstractions;

/// <summary>
/// Publishes an instance change to in-process subscribers and to the event
/// channel so that other nodes can notify their own subscribers.
/// </summary>
public interface IInstanceChangePublisher
{
    Task PublishAsync(
        Guid serviceId,
        string serviceKey,
        InstanceChangeType changeType,
        string? instanceId,
        CancellationToken cancellationToken = default);
}
