using SiNan.Domain.Configuration;
using SiNan.Infrastructure.Caching;
using Xunit;

namespace SiNan.UnitTests.Caching;

public class InMemoryConfigCacheTests
{
    private static ConfigRelease CreateRelease(Guid scopeId, long version) => new(
        Guid.NewGuid(),
        scopeId,
        Guid.NewGuid(),
        version,
        $"key-{version}",
        $"release-{version}",
        string.Empty,
        configurationsJson: null,
        content: "content",
        md5: null,
        publishedBy: "tester",
        DateTimeOffset.UtcNow);

    [Fact]
    public void Latest_release_is_cached_and_invalidated()
    {
        var cache = new InMemoryConfigCache();
        var scopeId = Guid.NewGuid();
        var release = CreateRelease(scopeId, 1);

        Assert.False(cache.TryGetLatestRelease(scopeId, out _));

        cache.SetLatestRelease(release);
        Assert.True(cache.TryGetLatestRelease(scopeId, out var cached));
        Assert.Same(release, cached);

        cache.Invalidate(scopeId);
        Assert.False(cache.TryGetLatestRelease(scopeId, out _));
    }
}
