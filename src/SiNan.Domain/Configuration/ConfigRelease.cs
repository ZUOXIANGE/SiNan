using SiNan.Domain.Primitives;

namespace SiNan.Domain.Configuration;

/// <summary>
/// A published version. Apollo releases carry the configurations map and a unique
/// release key (used for 304 handling); Nacos releases carry content and md5.
/// </summary>
public sealed class ConfigRelease : Entity<Guid>
{
    private ConfigRelease()
        : base(Guid.Empty)
    {
    }

    public ConfigRelease(
        Guid id,
        Guid scopeId,
        Guid versionId,
        long version,
        string releaseKey,
        string name,
        string comment,
        string? configurationsJson,
        string? content,
        string? md5,
        string publishedBy,
        DateTimeOffset now,
        string? branchName = null)
        : base(id)
    {
        ScopeId = scopeId;
        VersionId = versionId;
        Version = version;
        ReleaseKey = releaseKey;
        Name = string.IsNullOrWhiteSpace(name) ? $"release-{version}" : name.Trim();
        Comment = comment?.Trim() ?? string.Empty;
        ConfigurationsJson = configurationsJson;
        Content = content;
        Md5 = md5;
        PublishedBy = publishedBy;
        PublishedAt = now;
        BranchName = string.IsNullOrWhiteSpace(branchName) ? null : branchName.Trim();
    }

    public Guid ScopeId { get; private set; }

    public Guid VersionId { get; private set; }

    public long Version { get; private set; }

    public string ReleaseKey { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string Comment { get; private set; } = string.Empty;

    public string? ConfigurationsJson { get; private set; }

    public string? Content { get; private set; }

    public string? Md5 { get; private set; }

    public bool IsAbandoned { get; private set; }

    /// <summary>Gray branch this release belongs to; null for formal releases.</summary>
    public string? BranchName { get; private set; }

    public string PublishedBy { get; private set; } = string.Empty;

    public DateTimeOffset PublishedAt { get; private set; }

    public void Abandon() => IsAbandoned = true;
}
