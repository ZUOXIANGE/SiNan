using System.Collections.Concurrent;
using SiNan.Application.Abstractions;
using SiNan.Domain.Configuration;

namespace SiNan.Infrastructure.Caching;

/// <summary>
/// Per node cache of the latest release. The cache is invalidated whenever a
/// change notification arrives, so a publish is visible to readers immediately
/// after it commits (ADR-0003).
/// </summary>
public sealed class InMemoryConfigCache : IConfigCache
{
    private readonly ConcurrentDictionary<Guid, ConfigRelease> _releases = new();

    public bool TryGetLatestRelease(Guid scopeId, out ConfigRelease? release) =>
        _releases.TryGetValue(scopeId, out release);

    public void SetLatestRelease(ConfigRelease release) => _releases[release.ScopeId] = release;

    public void Invalidate(Guid scopeId) => _releases.TryRemove(scopeId, out _);
}
