using System.Text.Json;
using SiNan.Application.Abstractions;
using SiNan.Domain.Registry;
using SiNan.Shared.Events;

namespace SiNan.Application.Registry;

public sealed class InstanceChangePublisher(
    IInstanceChangeNotifier notifier,
    IOutboxWriter outbox,
    INodeIdentity nodeIdentity,
    TimeProvider timeProvider) : IInstanceChangePublisher
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task PublishAsync(
        Guid serviceId,
        string serviceKey,
        InstanceChangeType changeType,
        string? instanceId,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        await notifier.PublishAsync(
            new InstanceChangeEvent(serviceId, serviceKey, changeType, instanceId, now),
            cancellationToken);

        await outbox.EnqueueAsync(
            new SiNanEvent(
                Guid.NewGuid().ToString("n"),
                $"registry.instance.{changeType.ToString().ToLowerInvariant()}",
                "registry",
                serviceKey,
                0,
                now,
                $"SiNan.Registry@{nodeIdentity.NodeId}",
                null,
                JsonSerializer.Serialize(
                    new
                    {
                        serviceId,
                        serviceKey,
                        instanceId,
                        changeType = changeType.ToString()
                    },
                    Json)),
            cancellationToken);
    }
}
