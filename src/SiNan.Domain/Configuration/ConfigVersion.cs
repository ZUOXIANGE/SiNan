using System.Security.Cryptography;
using System.Text;
using SiNan.Domain.Primitives;

namespace SiNan.Domain.Configuration;

public sealed record ConfigVersionItem(string Key, string Value, ConfigItemType Type, string Comment, int LineNumber);

/// <summary>
/// Immutable snapshot of a scope. Apollo scopes carry key/value items, Nacos
/// scopes carry raw content with its type and md5; both representations are kept
/// so that no protocol semantics are lost in translation (ADR-0014).
/// </summary>
public sealed class ConfigVersion : Entity<Guid>
{
    private readonly List<ConfigVersionItem> _items = [];

    private ConfigVersion()
        : base(Guid.Empty)
    {
    }

    private ConfigVersion(Guid id, Guid scopeId, long version, ConfigFormat format, string comment, string createdBy, DateTimeOffset now)
        : base(id)
    {
        ScopeId = scopeId;
        Version = version;
        Format = format;
        Comment = comment?.Trim() ?? string.Empty;
        CreatedBy = createdBy;
        CreatedAt = now;
    }

    public Guid ScopeId { get; private set; }

    public long Version { get; private set; }

    public ConfigFormat Format { get; private set; }

    public string? Content { get; private set; }

    public string? Md5 { get; private set; }

    public string? Tag { get; private set; }

    public string Comment { get; private set; } = string.Empty;

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyList<ConfigVersionItem> Items => _items;

    /// <summary>
    /// Rehydrates the item snapshot when a version is loaded from storage.
    /// </summary>
    public void RestoreItems(IEnumerable<ConfigVersionItem> items)
    {
        _items.Clear();
        _items.AddRange(items.OrderBy(item => item.LineNumber).ThenBy(item => item.Key, StringComparer.Ordinal));
    }

    public static ConfigVersion FromItems(
        Guid id,
        Guid scopeId,
        long version,
        ConfigFormat format,
        IEnumerable<ConfigVersionItem> items,
        string comment,
        string createdBy,
        DateTimeOffset now)
    {
        var snapshot = new ConfigVersion(id, scopeId, version, format, comment, createdBy, now);
        snapshot._items.AddRange(items.OrderBy(item => item.LineNumber).ThenBy(item => item.Key, StringComparer.Ordinal));
        return snapshot;
    }

    public static ConfigVersion FromContent(
        Guid id,
        Guid scopeId,
        long version,
        ConfigFormat format,
        string content,
        string? tag,
        string comment,
        string createdBy,
        DateTimeOffset now)
    {
        var snapshot = new ConfigVersion(id, scopeId, version, format, comment, createdBy, now)
        {
            Content = content ?? string.Empty,
            Tag = tag,
            Md5 = ComputeMd5(content ?? string.Empty)
        };

        return snapshot;
    }

    public static string ComputeMd5(string content) =>
        Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(content)));
}
