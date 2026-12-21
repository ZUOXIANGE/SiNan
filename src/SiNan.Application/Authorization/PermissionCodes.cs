namespace SiNan.Application.Authorization;

/// <summary>
/// Static permission catalog. Roles reference these codes; the catalog is code
/// owned so that adding a permission is a reviewed change.
/// </summary>
public static class PermissionCodes
{
    public const string IdentityView = "identity:view";
    public const string IdentityManage = "identity:manage";

    public const string GovernanceView = "governance:view";
    public const string GovernanceManage = "governance:manage";

    public const string AuditView = "audit:view";

    public const string ConfigView = "config:view";
    public const string ConfigEdit = "config:edit";
    public const string ConfigPublish = "config:publish";
    public const string ConfigRollback = "config:rollback";
    public const string ConfigDelete = "config:delete";

    public const string RegistryView = "registry:view";
    public const string RegistryManage = "registry:manage";

    public static readonly IReadOnlyList<string> All =
    [
        IdentityView,
        IdentityManage,
        GovernanceView,
        GovernanceManage,
        AuditView,
        ConfigView,
        ConfigEdit,
        ConfigPublish,
        ConfigRollback,
        ConfigDelete,
        RegistryView,
        RegistryManage
    ];

    public static readonly IReadOnlyList<PermissionDescriptor> Catalog =
    [
        new(IdentityView, "View users, roles and access keys."),
        new(IdentityManage, "Create users and roles, assign roles and permissions."),
        new(GovernanceView, "View resource grants."),
        new(GovernanceManage, "Create and revoke resource grants."),
        new(AuditView, "Query the audit trail."),
        new(ConfigView, "Read configuration scopes, items, releases and history."),
        new(ConfigEdit, "Create scopes, edit draft content and manage gray branches."),
        new(ConfigPublish, "Publish a configuration release."),
        new(ConfigRollback, "Roll a scope back to an earlier release."),
        new(ConfigDelete, "Delete configuration items, branches and scopes."),
        new(RegistryView, "Read services, instances and discovery results."),
        new(RegistryManage, "Create services and register, update or deregister instances.")
    ];
}

public sealed record PermissionDescriptor(string Code, string Description)
{
    public string Domain => Code.Split(':')[0];

    public string Action => Code.Split(':')[1];
}

public static class RoleNames
{
    public const string SuperAdmin = "super-admin";
    public const string Auditor = "auditor";
    public const string Operator = "operator";
    public const string Viewer = "viewer";
}
