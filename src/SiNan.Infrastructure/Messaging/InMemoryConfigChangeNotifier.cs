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

    private readonly List<Channel<ConfigChangeNotification>> _globalSubscribers = [];

    public Task PublishAsync(ConfigChangeNotification notification, CancellationToken cancellationToken = default)
    {
        if (_subscribers.TryGetValue(notification.NotificationKey, out var channels))
        {
            foreach (var channel in channels.ToArray())
            {
                channel.Writer.TryWrite(notification);
            }
        }

        lock (_globalSubscribers)
        {
            foreach (var channel in _globalSubscribers.ToArray())
            {
                channel.Writer.TryWrite(notification);
            }
        }

        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<ConfigChangeNotification> SubscribeAllAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateUnbounded<ConfigChangeNotification>();

        lock (_globalSubscribers)
        {
            _globalSubscribers.Add(channel);
        }

        try
        {
            await foreach (var notification in channel.Reader.ReadAllAsync(cancellationToken))
            {
                yield return notification;
            }
        }
        finally
        {
            channel.Writer.TryComplete();

            lock (_globalSubscribers)
            {
                _globalSubscribers.Remove(channel);
            }
        }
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
