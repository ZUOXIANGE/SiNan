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
}

public static class RoleNames
{
    public const string SuperAdmin = "super-admin";
    public const string Auditor = "auditor";
    public const string Operator = "operator";
    public const string Viewer = "viewer";
}
