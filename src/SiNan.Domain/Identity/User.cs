using SiNan.Domain.Primitives;

namespace SiNan.Domain.Identity;

/// <summary>
/// Platform user. Client credentials for the Apollo and Nacos adapters are
/// modelled separately (see <see cref="AccessKey"/> and the protocol adapters);
/// management console users must never be reused as client identities.
/// </summary>
public sealed class User : AggregateRoot<Guid>
{
    private User()
        : base(Guid.Empty)
    {
    }

    public User(Guid id, string username, string displayName, string email, DateTimeOffset now)
        : base(id)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new DomainException("user.username_required", "Username is required.");
        }

        Username = username.Trim();
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? Username : displayName.Trim();
        Email = email?.Trim() ?? string.Empty;
        Enabled = true;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public string Username { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public bool Enabled { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public void SetPasswordHash(string passwordHash, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainException("user.password_required", "Password hash is required.");
        }

        PasswordHash = passwordHash;
        UpdatedAt = now;
    }

    public void SetEnabled(bool enabled, DateTimeOffset now)
    {
        Enabled = enabled;
        UpdatedAt = now;
    }

    public void UpdateProfile(string displayName, string email, DateTimeOffset now)
    {
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? Username : displayName.Trim();
        Email = email?.Trim() ?? string.Empty;
        UpdatedAt = now;
    }
}
