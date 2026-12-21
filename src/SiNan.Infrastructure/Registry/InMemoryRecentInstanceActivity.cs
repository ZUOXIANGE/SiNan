using SiNan.Application.Abstractions;

namespace SiNan.Infrastructure.Registry;

/// <summary>
/// Bounded, node local ring buffer of the most recent instance changes. It never
/// blocks writers: when the buffer is full the oldest entry is dropped.
/// </summary>
internal sealed class InMemoryRecentInstanceActivity : IRecentInstanceActivity
{
    private const int Capacity = 200;

    private readonly object _lock = new();
    private readonly Queue<InstanceActivityEntry> _entries = new(Capacity);

    public void Record(InstanceActivityEntry entry)
    {
        lock (_lock)
        {
            _entries.Enqueue(entry);

            while (_entries.Count > Capacity)
            {
                _entries.Dequeue();
            }
        }
    }

    public IReadOnlyList<InstanceActivityEntry> GetRecent(int limit)
    {
        lock (_lock)
        {
            return _entries
                .Reverse()
                .Take(Math.Max(limit, 0))
                .ToArray();
        }
    }
}
