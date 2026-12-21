using SiNan.Application.Abstractions;
using SiNan.Infrastructure.Messaging;
using Xunit;

namespace SiNan.UnitTests.Messaging;

public class InMemoryConfigChangeNotifierTests
{
    [Fact]
    public async Task Subscribers_receive_changes_for_their_watch_keys()
    {
        var notifier = new InMemoryConfigChangeNotifier();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var stream = notifier.SubscribeAsync(["orders+default+application"], cancellation.Token);
        await using var enumerator = stream.GetAsyncEnumerator(cancellation.Token);
        var moveNext = enumerator.MoveNextAsync();

        // Give the subscription a moment to register before publishing.
        await Task.Delay(50, cancellation.Token);

        var notification = new ConfigChangeNotification(
            Guid.NewGuid(),
            "orders+default+application",
            7,
            Guid.NewGuid(),
            DateTimeOffset.UtcNow);

        await notifier.PublishAsync(notification, cancellation.Token);

        Assert.True(await moveNext);
        Assert.Equal(notification, enumerator.Current);
    }

    [Fact]
    public async Task Changes_for_other_keys_are_not_delivered()
    {
        var notifier = new InMemoryConfigChangeNotifier();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));

        var stream = notifier.SubscribeAsync(["orders+default+application"], cancellation.Token);
        await using var enumerator = stream.GetAsyncEnumerator(cancellation.Token);
        var moveNext = enumerator.MoveNextAsync();

        await Task.Delay(50, CancellationToken.None);

        await notifier.PublishAsync(
            new ConfigChangeNotification(
                Guid.NewGuid(),
                "payments+default+application",
                1,
                Guid.NewGuid(),
                DateTimeOffset.UtcNow),
            CancellationToken.None);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await moveNext);
    }
}
