using SiNan.Domain.Primitives;

namespace SiNan.Domain.Identity;

/// <summary>
/// Role that carries a set of permission codes. Permission codes come from the
/// static catalog in the application layer; the role only references them.
/// </summary>
public sealed class Role : AggregateRoot<Guid>
{
    private readonly List<RolePermission> _permissions = [];

    private Role()
        : base(Guid.Empty)
    {
    }

    public Role(Guid id, string name, string description, bool isSystem, DateTimeOffset now)
        : base(id)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("role.name_required", "Role name is required.");
        }

        Name = name.Trim();
        Description = description?.Trim() ?? string.Empty;
        IsSystem = isSystem;
        CreatedAt = now;
    }

    public string Name { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public bool IsSystem { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyList<RolePermission> Permissions => _permissions;

    public void GrantPermission(string permissionCode)
    {
        if (string.IsNullOrWhiteSpace(permissionCode))
        {
            throw new DomainException("role.permission_required", "Permission code is required.");
        }

        if (_permissions.Any(permission => permission.PermissionCode == permissionCode))
        {
            return;
        }

        _permissions.Add(new RolePermission(Id, permissionCode));
    }

    public void RevokePermission(string permissionCode) =>
        _permissions.RemoveAll(permission => permission.PermissionCode == permissionCode);
}

public sealed class RolePermission
{
    private RolePermission()
    {
    }

    public RolePermission(Guid roleId, string permissionCode)
    {
        RoleId = roleId;
        PermissionCode = permissionCode;
    }

    public Guid RoleId { get; private set; }

    public string PermissionCode { get; private set; } = string.Empty;
}

public sealed class UserRole
{
    private UserRole()
    {
    }

    public UserRole(Guid userId, Guid roleId)
    {
        UserId = userId;
        RoleId = roleId;
    }

    public Guid UserId { get; private set; }

    public Guid RoleId { get; private set; }
}
