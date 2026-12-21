using SiNan.Domain.Primitives;

namespace SiNan.Domain.Configuration;

/// <summary>
/// Mutable working copy item (Apollo style key/value configuration).
/// </summary>
public sealed class ConfigItem : Entity<Guid>
{
    private ConfigItem()
        : base(Guid.Empty)
    {
    }

    public ConfigItem(
        Guid id,
        Guid scopeId,
        string key,
        string value,
        ConfigItemType type,
        string comment,
        int lineNumber,
        string updatedBy,
        DateTimeOffset now)
        : base(id)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new DomainException("item.key_required", "Item key is required.");
        }

        ScopeId = scopeId;
        Key = key.Trim();
        Value = value ?? string.Empty;
        Type = type;
        Comment = comment?.Trim() ?? string.Empty;
        LineNumber = lineNumber;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    public Guid ScopeId { get; private set; }

    public string Key { get; private set; } = string.Empty;

    public string Value { get; private set; } = string.Empty;

    public ConfigItemType Type { get; private set; }

    public string Comment { get; private set; } = string.Empty;

    public int LineNumber { get; private set; }

    public string UpdatedBy { get; private set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; private set; }

    public void Update(string value, ConfigItemType type, string comment, int lineNumber, string updatedBy, DateTimeOffset now)
    {
        Value = value ?? string.Empty;
        Type = type;
        Comment = comment?.Trim() ?? string.Empty;
        LineNumber = lineNumber;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }
}
