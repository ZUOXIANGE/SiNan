using SiNan.Domain.Registry;
using SiNan.Infrastructure.Registry;
using Xunit;

namespace SiNan.UnitTests.Registry;

public class InMemoryInstanceChangeNotifierTests
{
    [Fact]
    public async Task Subscribers_receive_changes_for_their_service()
    {
        var notifier = new InMemoryInstanceChangeNotifier();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var stream = notifier.SubscribeAsync("public@@DEFAULT_GROUP@@orders", cancellation.Token);
        await using var enumerator = stream.GetAsyncEnumerator(cancellation.Token);
        var moveNext = enumerator.MoveNextAsync();

        await Task.Delay(50, cancellation.Token);

        var change = new InstanceChangeEvent(
            Guid.NewGuid(),
            "public@@DEFAULT_GROUP@@orders",
            InstanceChangeType.Registered,
            "instance-1",
            DateTimeOffset.UtcNow);

        await notifier.PublishAsync(change, cancellation.Token);

        Assert.True(await moveNext);
        Assert.Equal(change, enumerator.Current);
    }

    [Fact]
    public async Task Changes_for_other_services_are_not_delivered()
    {
        var notifier = new InMemoryInstanceChangeNotifier();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));

        var stream = notifier.SubscribeAsync("public@@DEFAULT_GROUP@@orders", cancellation.Token);
        await using var enumerator = stream.GetAsyncEnumerator(cancellation.Token);
        var moveNext = enumerator.MoveNextAsync();

        await Task.Delay(50, CancellationToken.None);

        await notifier.PublishAsync(
            new InstanceChangeEvent(
                Guid.NewGuid(),
                "public@@DEFAULT_GROUP@@payments",
                InstanceChangeType.Registered,
                "instance-1",
                DateTimeOffset.UtcNow),
            CancellationToken.None);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await moveNext);
    }
}
