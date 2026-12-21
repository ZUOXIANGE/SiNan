using System.Collections.Concurrent;
using System.Threading.Channels;
using SiNan.Application.Abstractions;
using SiNan.Domain.Registry;

namespace SiNan.Infrastructure.Registry;

/// <summary>
/// In-process fan out of instance changes per service key.
/// </summary>
public sealed class InMemoryInstanceChangeNotifier : IInstanceChangeNotifier
{
    private readonly ConcurrentDictionary<string, List<Channel<InstanceChangeEvent>>> _subscribers = new(StringComparer.Ordinal);

    public Task PublishAsync(InstanceChangeEvent change, CancellationToken cancellationToken = default)
    {
        if (_subscribers.TryGetValue(change.ServiceKey, out var channels))
        {
            foreach (var channel in channels.ToArray())
            {
                channel.Writer.TryWrite(change);
            }
        }

        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<InstanceChangeEvent> SubscribeAsync(
        string serviceKey,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateUnbounded<InstanceChangeEvent>();
        var list = _subscribers.GetOrAdd(serviceKey, _ => []);

        lock (list)
        {
            list.Add(channel);
        }

        try
        {
            await foreach (var change in channel.Reader.ReadAllAsync(cancellationToken))
            {
                yield return change;
            }
        }
        finally
        {
            channel.Writer.TryComplete();

            if (_subscribers.TryGetValue(serviceKey, out var current))
            {
                lock (current)
                {
                    current.Remove(channel);
                }
            }
        }
    }
}
