using SiNan.Domain.Registry;

namespace SiNan.Application.Abstractions;

/// <summary>
/// In-process fan out of instance changes. Subscribers are bound to a service
/// key; cross node propagation happens through the registry event channel.
/// </summary>
public interface IInstanceChangeNotifier
{
    Task PublishAsync(InstanceChangeEvent change, CancellationToken cancellationToken = default);

    IAsyncEnumerable<InstanceChangeEvent> SubscribeAsync(string serviceKey, CancellationToken cancellationToken);
}
