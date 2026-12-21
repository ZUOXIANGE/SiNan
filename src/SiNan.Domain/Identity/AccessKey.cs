using SiNan.Domain.Primitives;

namespace SiNan.Domain.Identity;

/// <summary>
/// Access key pair for protocol clients (Apollo style access key signing and
/// similar schemes). Only the secret hash is stored.
/// </summary>
public sealed class AccessKey : Entity<Guid>
{
    private AccessKey()
        : base(Guid.Empty)
    {
    }

    public AccessKey(Guid id, Guid userId, string key, string secretHash, string description, DateTimeOffset now)
        : base(id)
    {
        UserId = userId;
        Key = key;
        SecretHash = secretHash;
        Description = description?.Trim() ?? string.Empty;
        Enabled = true;
        CreatedAt = now;
    }

    public Guid UserId { get; private set; }

    public string Key { get; private set; } = string.Empty;

    public string SecretHash { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public bool Enabled { get; private set; }

    public DateTimeOffset? ExpiresAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public void SetEnabled(bool enabled) => Enabled = enabled;

    public void SetExpiry(DateTimeOffset? expiresAt) => ExpiresAt = expiresAt;
}
