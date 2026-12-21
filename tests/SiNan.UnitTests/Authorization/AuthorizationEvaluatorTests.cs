using SiNan.Application.Authorization;
using SiNan.Domain.Governance;
using SiNan.Domain.Identity;
using SiNan.UnitTests.Authorization.Fakes;
using Xunit;

namespace SiNan.UnitTests.Authorization;

public class AuthorizationEvaluatorTests
{
    private readonly FakeUserStore _users = new();
    private readonly FakeRoleStore _roles = new();
    private readonly FakeGrantStore _grants = new();

    private AuthorizationEvaluator CreateEvaluator() => new(_users, _roles, _grants);

    private User AddUser(string username = "alice", bool enabled = true)
    {
        var now = DateTimeOffset.UtcNow;
        var user = new User(Guid.NewGuid(), username, username, $"{username}@example.com", now);
        user.SetPasswordHash("hash", now);
        user.SetEnabled(enabled, now);
        _users.Add(user);
        return user;
    }

    private Role AddRole(string name, params string[] permissions)
    {
        var role = new Role(Guid.NewGuid(), name, name, isSystem: true, DateTimeOffset.UtcNow);
        foreach (var permission in permissions)
        {
            role.GrantPermission(permission);
        }

        _roles.Add(role);
        return role;
    }

    [Fact]
    public async Task Super_admin_is_allowed_for_any_permission()
    {
        var user = AddUser();
        var role = AddRole(RoleNames.SuperAdmin);
        _users.SetRoles(user.Id, role.Id);

        var decision = await CreateEvaluator().EvaluateAsync(
            new AuthorizationRequest(user.Id, PermissionCodes.IdentityManage));

        Assert.True(decision.Allowed);
        Assert.Equal("super-admin", decision.Reason);
    }

    [Fact]
    public async Task Role_permission_allows_and_missing_permission_denies()
    {
        var user = AddUser();
        var role = AddRole(RoleNames.Auditor, PermissionCodes.AuditView);
        _users.SetRoles(user.Id, role.Id);
        var evaluator = CreateEvaluator();

        var allowed = await evaluator.EvaluateAsync(new AuthorizationRequest(user.Id, PermissionCodes.AuditView));
        var denied = await evaluator.EvaluateAsync(new AuthorizationRequest(user.Id, PermissionCodes.IdentityManage));

        Assert.True(allowed.Allowed);
        Assert.False(denied.Allowed);
        Assert.Equal("no-permission", denied.Reason);
    }

    [Fact]
    public async Task Edit_grant_does_not_allow_publishing()
    {
        var user = AddUser();
        _grants.Add(new ResourceGrant(
            Guid.NewGuid(),
            GrantSubjectType.User,
            user.Id,
            ResourceType.Namespace,
            "orders",
            GrantAction.View | GrantAction.Edit,
            "tests",
            DateTimeOffset.UtcNow));

        var evaluator = CreateEvaluator();

        var edit = await evaluator.EvaluateAsync(new AuthorizationRequest(
            user.Id,
            ResourceType: ResourceType.Namespace,
            ResourceId: "orders",
            Action: GrantAction.Edit));

        var publish = await evaluator.EvaluateAsync(new AuthorizationRequest(
            user.Id,
            ResourceType: ResourceType.Namespace,
            ResourceId: "orders",
            Action: GrantAction.Publish));

        Assert.True(edit.Allowed);
        Assert.False(publish.Allowed);
    }

    [Fact]
    public async Task Role_grants_apply_to_their_members()
    {
        var user = AddUser();
        var role = AddRole("release-managers");
        _users.SetRoles(user.Id, role.Id);
        _grants.Add(new ResourceGrant(
            Guid.NewGuid(),
            GrantSubjectType.Role,
            role.Id,
            ResourceType.Namespace,
            "*",
            GrantAction.Publish,
            "tests",
            DateTimeOffset.UtcNow));

        var decision = await CreateEvaluator().EvaluateAsync(new AuthorizationRequest(
            user.Id,
            ResourceType: ResourceType.Namespace,
            ResourceId: "payments",
            Action: GrantAction.Publish));

        Assert.True(decision.Allowed);
        Assert.Equal("resource-grant", decision.Reason);
    }

    [Fact]
    public async Task Disabled_and_unknown_users_are_denied()
    {
        var disabled = AddUser("disabled", enabled: false);
        var evaluator = CreateEvaluator();

        var disabledDecision = await evaluator.EvaluateAsync(
            new AuthorizationRequest(disabled.Id, PermissionCodes.AuditView));
        var unknownDecision = await evaluator.EvaluateAsync(
            new AuthorizationRequest(Guid.NewGuid(), PermissionCodes.AuditView));

        Assert.False(disabledDecision.Allowed);
        Assert.Equal("user.disabled", disabledDecision.Reason);
        Assert.False(unknownDecision.Allowed);
        Assert.Equal("user.not_found", unknownDecision.Reason);
    }

    [Fact]
    public async Task Permissions_are_the_union_of_all_roles()
    {
        var user = AddUser();
        var auditor = AddRole(RoleNames.Auditor, PermissionCodes.AuditView);
        var viewer = AddRole(RoleNames.Viewer, PermissionCodes.ConfigView, PermissionCodes.RegistryView);
        _users.SetRoles(user.Id, auditor.Id, viewer.Id);

        var permissions = await CreateEvaluator().GetPermissionsAsync(user.Id);

        Assert.Contains(PermissionCodes.AuditView, permissions);
        Assert.Contains(PermissionCodes.ConfigView, permissions);
        Assert.Contains(PermissionCodes.RegistryView, permissions);
        Assert.DoesNotContain(PermissionCodes.IdentityManage, permissions);
    }
}
