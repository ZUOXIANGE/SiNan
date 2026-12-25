using Microsoft.Extensions.Hosting;
using SiNan.Application.Abstractions;

namespace SiNan.Compatibility.Nacos;

/// <summary>
/// Pushes configuration and instance changes to the gRPC connections that
/// registered a listener or a subscription. Pushes carry the current state so a
/// client can apply it directly; acknowledgements arrive on the bi-stream.
/// </summary>
internal sealed class NacosPushHostedService(
    IConfigChangeNotifier configNotifier,
    IInstanceChangeNotifier instanceNotifier,
    NacosConnectionRegistry connections,
    NacosPushDispatcher dispatcher) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(PushConfigChangesAsync(stoppingToken), PushInstanceChangesAsync(stoppingToken));

    private async Task PushConfigChangesAsync(CancellationToken cancellationToken)
    {
        await foreach (var notification in configNotifier.SubscribeAllAsync(cancellationToken))
        {
            foreach (var connection in connections.All)
            {
                foreach (var listener in connection.Listeners.Values)
                {
                    if (string.Equals(listener.NotificationKey, notification.NotificationKey, StringComparison.Ordinal))
                    {
                        await dispatcher.PushConfigAsync(connection, listener, cancellationToken);
                    }
                }
            }
        }
    }

    private async Task PushInstanceChangesAsync(CancellationToken cancellationToken)
    {
        await foreach (var change in instanceNotifier.SubscribeAllAsync(cancellationToken))
        {
            foreach (var connection in connections.All)
            {
                foreach (var subscription in connection.Subscriptions.Values)
                {
                    if (string.Equals(subscription.ServiceKey, change.ServiceKey, StringComparison.Ordinal))
                    {
                        await dispatcher.PushServiceAsync(connection, subscription, cancellationToken);
                    }
                }
            }
        }
    }
}
