using SiNan.Domain.Configuration;

namespace SiNan.Application.Abstractions;

/// <summary>
/// Per node cache of the latest release per scope. Entries are invalidated on
/// change notifications, so a publish becomes visible to readers immediately
/// after it commits (ADR-0003).
/// </summary>
public interface IConfigCache
{
    bool TryGetLatestRelease(Guid scopeId, out ConfigRelease? release);

    void SetLatestRelease(ConfigRelease release);

    void Invalidate(Guid scopeId);
}
