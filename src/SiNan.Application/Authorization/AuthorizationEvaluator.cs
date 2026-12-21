using SiNan.Application.Abstractions;
using SiNan.Domain.Governance;

namespace SiNan.Application.Authorization;

public sealed record AuthorizationRequest(
    Guid UserId,
    string? PermissionCode = null,
    ResourceType? ResourceType = null,
    string? ResourceId = null,
    GrantAction Action = GrantAction.None);

public sealed record AuthorizationDecision(bool Allowed, string Reason)
{
    public static AuthorizationDecision Allow(string reason) => new(true, reason);

    public static AuthorizationDecision Deny(string reason) => new(false, reason);
}

/// <summary>
/// Evaluates management authorization. Global permissions come from roles,
/// resource scoped actions come from resource grants. Editing never implies
/// publishing, rolling back or deleting.
/// </summary>
public sealed class AuthorizationEvaluator(
    IUserStore users,
    IRoleStore roles,
    IGrantStore grants)
{
    public async Task<AuthorizationDecision> EvaluateAsync(
        AuthorizationRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await users.FindByIdAsync(request.UserId, cancellationToken);
        if (user is null)
        {
            return AuthorizationDecision.Deny("user.not_found");
        }

        if (!user.Enabled)
        {
            return AuthorizationDecision.Deny("user.disabled");
        }

        var roleIds = await users.GetRoleIdsAsync(user.Id, cancellationToken);
        var roleNames = new List<string>();
        var permissionCodes = new HashSet<string>(StringComparer.Ordinal);

        foreach (var roleId in roleIds)
        {
            var role = await roles.FindByIdAsync(roleId, cancellationToken);
            if (role is null)
            {
                continue;
            }

            roleNames.Add(role.Name);

            foreach (var code in await roles.GetPermissionCodesAsync(roleId, cancellationToken))
            {
                permissionCodes.Add(code);
            }
        }

        if (roleNames.Contains(RoleNames.SuperAdmin, StringComparer.Ordinal))
        {
            return AuthorizationDecision.Allow("super-admin");
        }

        if (!string.IsNullOrWhiteSpace(request.PermissionCode) && permissionCodes.Contains(request.PermissionCode))
        {
            return AuthorizationDecision.Allow("permission");
        }

        if (request.ResourceType is not null && request.Action != GrantAction.None)
        {
            var subjects = new List<(GrantSubjectType SubjectType, Guid SubjectId)>
            {
                (GrantSubjectType.User, user.Id)
            };
            subjects.AddRange(roleIds.Select(roleId => (GrantSubjectType.Role, roleId)));

            var subjectGrants = await grants.ListForSubjectsAsync(subjects, cancellationToken);
            var resourceId = string.IsNullOrWhiteSpace(request.ResourceId) ? "*" : request.ResourceId;

            var match = subjectGrants.FirstOrDefault(grant =>
                grant.Matches(request.ResourceType.Value, resourceId) && grant.Allows(request.Action));

            if (match is not null)
            {
                return AuthorizationDecision.Allow("resource-grant");
            }
        }

        return AuthorizationDecision.Deny("no-permission");
    }

    public async Task<IReadOnlyCollection<string>> GetPermissionsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var roleIds = await users.GetRoleIdsAsync(userId, cancellationToken);
        var codes = new HashSet<string>(StringComparer.Ordinal);

        foreach (var roleId in roleIds)
        {
            foreach (var code in await roles.GetPermissionCodesAsync(roleId, cancellationToken))
            {
                codes.Add(code);
            }
        }

        return codes;
    }

    public async Task<bool> IsSuperAdminAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var roleIds = await users.GetRoleIdsAsync(userId, cancellationToken);

        foreach (var roleId in roleIds)
        {
            var role = await roles.FindByIdAsync(roleId, cancellationToken);
            if (role is not null && string.Equals(role.Name, RoleNames.SuperAdmin, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
