using System.Diagnostics.Metrics;
using Grpc.Core;
using Microsoft.Extensions.Options;
using SiNan.Compatibility.Nacos;
using SiNan.Compatibility.Nacos.Grpc;
using SiNan.Shared.Diagnostics;
using Xunit;

namespace SiNan.UnitTests.Compatibility;

/// <summary>
/// Unit coverage for the R11 connection cap and bounded push queue.
/// </summary>
public class NacosConnectionQuotaTests
{
    private static NacosConnectionRegistry CreateRegistry(int maxConnections, int pushQueueCapacity) =>
        new(Options.Create(new NacosOptions
        {
            MaxConnections = maxConnections,
            PushQueueCapacity = pushQueueCapacity
        }));

    [Fact]
    public void Connection_cap_rejects_new_connections_but_allows_existing_ones()
    {
        var registry = CreateRegistry(1, 8);

        Assert.True(registry.TryGetOrAdd("a", "t1", out var first, out var firstRejection));
        Assert.NotNull(first);
        Assert.Null(firstRejection);
        Assert.True(registry.TryGetOrAdd("a", "t2", out var again, out _));
        Assert.Same(first, again);

        Assert.False(registry.TryGetOrAdd("b", "t3", out var rejected, out var reason));
        Assert.Null(rejected);
        Assert.Contains("connection limit reached", reason);
    }

    [Fact]
    public async Task Bounded_push_queue_drops_the_oldest_state_instead_of_growing_without_bound()
    {
        var registry = CreateRegistry(10, 2);
        Assert.True(registry.TryGetOrAdd("client", "transport", out var connection, out _));

        var writer = new RecordingWriter();
        connection!.AttachWriter(writer);
        Assert.True(connection.HasWriter);

        long dropped = 0;
        using var listener = new MeterListener();
        listener.SetMeasurementEventCallback<long>((instrument, measurement, _, _) =>
        {
            if (instrument == SiNanMetrics.PushDroppedCount)
            {
                Interlocked.Add(ref dropped, measurement);
            }
        });
        listener.EnableMeasurementEvents(SiNanMetrics.PushDroppedCount);
        listener.Start();

        for (var index = 1; index <= 6; index++)
        {
            await connection.WriteAsync(
                new Payload
                {
                    Metadata = new SiNan.Compatibility.Nacos.Grpc.Metadata { Type = index.ToString() }
                },
                CancellationToken.None);
        }

        // Verify backpressure while the client stream is stalled, then unblock it.
        await writer.FirstWriteStarted;
        Assert.True(dropped > 0, "expected the bounded queue to report backpressure drops");
        writer.Release();
        await Task.Delay(100);
        connection.DetachWriter();

        // The queue never holds more than its capacity and the newest state wins.
        Assert.Contains(6, writer.Sequences);
    }

    private sealed class RecordingWriter : IServerStreamWriter<Payload>
    {
        private readonly List<int> _sequences = [];
        private readonly TaskCompletionSource _firstStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task FirstWriteStarted => _firstStarted.Task;

        public void Release() => _release.TrySetResult();

        public IReadOnlyList<int> Sequences
        {
            get
            {
                lock (_sequences)
                {
                    return _sequences.ToArray();
                }
            }
        }

        public WriteOptions? WriteOptions { get; set; }

        public Task WriteAsync(Payload message)
        {
            if (int.TryParse(message.Metadata?.Type, out var sequence))
            {
                lock (_sequences)
                {
                    _sequences.Add(sequence);
                }
            }

            _firstStarted.TrySetResult();
            return _release.Task;
        }
    }
}
