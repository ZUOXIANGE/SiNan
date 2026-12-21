using System.Collections.Concurrent;
using System.Threading.Channels;
using SiNan.Application.Abstractions;

namespace SiNan.Infrastructure.Messaging;

/// <summary>
/// In-process fan out of configuration changes. Subscribers receive every change
/// published for any of their watch keys; protocol adapters decide how to react
/// (Apollo long polling response, Nacos gRPC push).
/// </summary>
public sealed class InMemoryConfigChangeNotifier : IConfigChangeNotifier
{
    private readonly ConcurrentDictionary<string, List<Channel<ConfigChangeNotification>>> _subscribers = new(StringComparer.Ordinal);

    public Task PublishAsync(ConfigChangeNotification notification, CancellationToken cancellationToken = default)
    {
        if (_subscribers.TryGetValue(notification.NotificationKey, out var channels))
        {
            foreach (var channel in channels.ToArray())
            {
                channel.Writer.TryWrite(notification);
            }
        }

        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<ConfigChangeNotification> SubscribeAsync(
        IReadOnlyCollection<string> watchKeys,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channels = new List<Channel<ConfigChangeNotification>>(watchKeys.Count);
        var merged = Channel.CreateUnbounded<ConfigChangeNotification>();

        foreach (var key in watchKeys.Distinct(StringComparer.Ordinal))
        {
            var channel = Channel.CreateUnbounded<ConfigChangeNotification>();
            var list = _subscribers.GetOrAdd(key, _ => []);

            lock (list)
            {
                list.Add(channel);
            }

            channels.Add(channel);
            _ = ForwardAsync(channel, merged, cancellationToken);
        }

        try
        {
            await foreach (var notification in merged.Reader.ReadAllAsync(cancellationToken))
            {
                yield return notification;
            }
        }
        finally
        {
            foreach (var channel in channels)
            {
                channel.Writer.TryComplete();
            }

            foreach (var key in watchKeys.Distinct(StringComparer.Ordinal))
            {
                if (_subscribers.TryGetValue(key, out var list))
                {
                    lock (list)
                    {
                        list.RemoveAll(channel => channels.Contains(channel));
                    }
                }
            }
        }
    }

    private static async Task ForwardAsync(
        Channel<ConfigChangeNotification> source,
        Channel<ConfigChangeNotification> destination,
        CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var notification in source.Reader.ReadAllAsync(cancellationToken))
            {
                destination.Writer.TryWrite(notification);
            }
        }
        catch (OperationCanceledException)
        {
            // Subscription ended.
        }
    }
}
