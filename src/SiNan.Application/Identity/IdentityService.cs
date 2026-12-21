using SiNan.Application.Abstractions;
using SiNan.Application.Authorization;
using SiNan.Domain.Identity;
using SiNan.Shared.Results;

namespace SiNan.Application.Identity;

public sealed record LoginResponse(string AccessToken, int TokenTtl, bool GlobalAdmin, string Username);

public sealed record UserSummary(
    Guid Id,
    string Username,
    string DisplayName,
    string Email,
    bool Enabled,
    IReadOnlyList<string> Roles);

public sealed record RoleSummary(
    Guid Id,
    string Name,
    string Description,
    bool IsSystem,
    IReadOnlyList<string> Permissions);

public sealed record CreatedAccessKey(Guid Id, string Key, string Secret, string Description);

/// <summary>
/// Identity use cases: first administrator bootstrap, login, user and role
/// management and client access keys.
/// </summary>
public sealed class IdentityService(
    IUserStore users,
    IRoleStore roles,
    IAccessKeyStore accessKeys,
    IPasswordHasher passwordHasher,
    ITokenIssuer tokenIssuer,
    TimeProvider timeProvider)
{
    private readonly Lazy<string> _dummyPasswordHash =
        new(() => passwordHasher.Hash("dummy-password-for-timing"));

    public async Task<Result<Guid>> BootstrapAsync(
        string username,
        string password,
        string? displayName,
        string? email,
        CancellationToken cancellationToken = default)
    {
        if (await users.AnyAsync(cancellationToken))
        {
            return Result<Guid>.Failure(
                Error.Conflict("identity.bootstrap_already_done", "An administrator already exists."));
        }

        await EnsureSystemRolesAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();
        var user = new User(Guid.NewGuid(), username, displayName ?? username, email ?? string.Empty, now);
        user.SetPasswordHash(passwordHasher.Hash(password), now);

        await users.AddAsync(user, cancellationToken);
        await users.SaveChangesAsync(cancellationToken);

        var superAdmin = await roles.FindByNameAsync(RoleNames.SuperAdmin, cancellationToken);
        await users.SetRolesAsync(user.Id, [superAdmin!.Id], cancellationToken);
        await users.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(user.Id);
    }

    public async Task<Result<LoginResponse>> LoginAsync(
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        var user = await users.FindByUsernameAsync(username, cancellationToken);

        if (user is null)
        {
            // Keep the timing comparable to a real verification to avoid user enumeration.
            passwordHasher.Verify(password, _dummyPasswordHash.Value);
            return Result<LoginResponse>.Failure(
                Error.Unauthorized("identity.invalid_credentials", "Invalid username or password."));
        }

        if (!passwordHasher.Verify(password, user.PasswordHash))
        {
            return Result<LoginResponse>.Failure(
                Error.Unauthorized("identity.invalid_credentials", "Invalid username or password."));
        }

        if (!user.Enabled)
        {
            return Result<LoginResponse>.Failure(Error.Forbidden("identity.user_disabled", "The user is disabled."));
        }

        var roleNames = await GetRoleNamesAsync(user.Id, cancellationToken);
        var globalAdmin = roleNames.Contains(RoleNames.SuperAdmin, StringComparer.Ordinal);
        var token = tokenIssuer.Issue(user.Id, user.Username, globalAdmin, roleNames);

        return Result<LoginResponse>.Success(
            new LoginResponse(token.AccessToken, token.ExpiresInSeconds, globalAdmin, user.Username));
    }

    public async Task<Result<Guid>> CreateUserAsync(
        string username,
        string password,
        string? displayName,
        string? email,
        CancellationToken cancellationToken = default)
    {
        if (await users.FindByUsernameAsync(username, cancellationToken) is not null)
        {
            return Result<Guid>.Failure(Error.Conflict("identity.user_exists", "The username already exists."));
        }

        var now = timeProvider.GetUtcNow();
        var user = new User(Guid.NewGuid(), username, displayName ?? username, email ?? string.Empty, now);
        user.SetPasswordHash(passwordHasher.Hash(password), now);

        await users.AddAsync(user, cancellationToken);
        await users.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(user.Id);
    }

    public async Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken cancellationToken = default)
    {
        var all = await users.ListAsync(cancellationToken);
        var summaries = new List<UserSummary>(all.Count);

        foreach (var user in all)
        {
            var roleNames = await GetRoleNamesAsync(user.Id, cancellationToken);
            summaries.Add(new UserSummary(
                user.Id,
                user.Username,
                user.DisplayName,
                user.Email,
                user.Enabled,
                roleNames));
        }

        return summaries;
    }

    public async Task<Result> SetUserRolesAsync(
        Guid userId,
        IReadOnlyCollection<Guid> roleIds,
        CancellationToken cancellationToken = default)
    {
        var user = await users.FindByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return Result.Failure(Error.NotFound("identity.user_not_found", "The user does not exist."));
        }

        foreach (var roleId in roleIds)
        {
            if (await roles.FindByIdAsync(roleId, cancellationToken) is null)
            {
                return Result.Failure(Error.NotFound("identity.role_not_found", $"Role {roleId} does not exist."));
            }
        }

        await users.SetRolesAsync(userId, roleIds, cancellationToken);
        await users.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<Result<Guid>> CreateRoleAsync(
        string name,
        string description,
        IReadOnlyCollection<string> permissionCodes,
        CancellationToken cancellationToken = default)
    {
        if (await roles.FindByNameAsync(name, cancellationToken) is not null)
        {
            return Result<Guid>.Failure(Error.Conflict("identity.role_exists", "The role already exists."));
        }

        var invalid = permissionCodes.Where(code => !PermissionCodes.All.Contains(code, StringComparer.Ordinal)).ToArray();
        if (invalid.Length > 0)
        {
            return Result<Guid>.Failure(
                Error.Validation("identity.unknown_permission", $"Unknown permission codes: {string.Join(", ", invalid)}"));
        }

        var role = new Role(Guid.NewGuid(), name, description, isSystem: false, timeProvider.GetUtcNow());
        foreach (var code in permissionCodes)
        {
            role.GrantPermission(code);
        }

        await roles.AddAsync(role, cancellationToken);
        await roles.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(role.Id);
    }

    public async Task<IReadOnlyList<RoleSummary>> ListRolesAsync(CancellationToken cancellationToken = default)
    {
        var all = await roles.ListAsync(cancellationToken);
        var summaries = new List<RoleSummary>(all.Count);

        foreach (var role in all)
        {
            var codes = await roles.GetPermissionCodesAsync(role.Id, cancellationToken);
            summaries.Add(new RoleSummary(role.Id, role.Name, role.Description, role.IsSystem, codes.ToArray()));
        }

        return summaries;
    }

    public async Task<Result> GrantRolePermissionsAsync(
        Guid roleId,
        IReadOnlyCollection<string> permissionCodes,
        CancellationToken cancellationToken = default)
    {
        var role = await roles.FindByIdAsync(roleId, cancellationToken);
        if (role is null)
        {
            return Result.Failure(Error.NotFound("identity.role_not_found", "The role does not exist."));
        }

        var invalid = permissionCodes.Where(code => !PermissionCodes.All.Contains(code, StringComparer.Ordinal)).ToArray();
        if (invalid.Length > 0)
        {
            return Result.Failure(
                Error.Validation("identity.unknown_permission", $"Unknown permission codes: {string.Join(", ", invalid)}"));
        }

        foreach (var code in permissionCodes)
        {
            role.GrantPermission(code);
        }

        await roles.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<CreatedAccessKey>> CreateAccessKeyAsync(
        Guid userId,
        string description,
        CancellationToken cancellationToken = default)
    {
        if (await users.FindByIdAsync(userId, cancellationToken) is null)
        {
            return Result<CreatedAccessKey>.Failure(
                Error.NotFound("identity.user_not_found", "The user does not exist."));
        }

        var key = $"sinan-{Guid.NewGuid():n}";
        var secret = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var accessKey = new AccessKey(
            Guid.NewGuid(),
            userId,
            key,
            passwordHasher.Hash(secret),
            description,
            timeProvider.GetUtcNow());

        await accessKeys.AddAsync(accessKey, cancellationToken);
        await accessKeys.SaveChangesAsync(cancellationToken);

        return Result<CreatedAccessKey>.Success(new CreatedAccessKey(accessKey.Id, key, secret, accessKey.Description));
    }

    public Task<bool> HasAnyUserAsync(CancellationToken cancellationToken = default) => users.AnyAsync(cancellationToken);

    private async Task<IReadOnlyList<string>> GetRoleNamesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var roleIds = await users.GetRoleIdsAsync(userId, cancellationToken);
        var names = new List<string>(roleIds.Count);

        foreach (var roleId in roleIds)
        {
            var role = await roles.FindByIdAsync(roleId, cancellationToken);
            if (role is not null)
            {
                names.Add(role.Name);
            }
        }

        return names;
    }

    private async Task EnsureSystemRolesAsync(CancellationToken cancellationToken)
    {
        var definitions = new (string Name, string Description, string[] Permissions)[]
        {
            (RoleNames.SuperAdmin, "Full administrative access.", PermissionCodes.All.ToArray()),
            (RoleNames.Auditor, "Read only access to audit and identity data.",
                [PermissionCodes.AuditView, PermissionCodes.IdentityView]),
            (RoleNames.Operator, "Operate configuration and registry resources.",
            [
                PermissionCodes.ConfigView,
                PermissionCodes.ConfigEdit,
                PermissionCodes.ConfigPublish,
                PermissionCodes.ConfigRollback,
                PermissionCodes.RegistryView,
                PermissionCodes.RegistryManage,
                PermissionCodes.GovernanceView
            ]),
            (RoleNames.Viewer, "Read only access to configuration and registry.",
                [PermissionCodes.ConfigView, PermissionCodes.RegistryView])
        };

        var now = timeProvider.GetUtcNow();
        var created = false;

        foreach (var (name, description, permissions) in definitions)
        {
            if (await roles.FindByNameAsync(name, cancellationToken) is not null)
            {
                continue;
            }

            var role = new Role(Guid.NewGuid(), name, description, isSystem: true, now);
            foreach (var permission in permissions)
            {
                role.GrantPermission(permission);
            }

            await roles.AddAsync(role, cancellationToken);
            created = true;
        }

        if (created)
        {
            await roles.SaveChangesAsync(cancellationToken);
        }
    }

}
