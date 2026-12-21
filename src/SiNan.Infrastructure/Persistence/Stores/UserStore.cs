using Microsoft.EntityFrameworkCore;
using SiNan.Application.Abstractions;
using SiNan.Domain.Identity;

namespace SiNan.Infrastructure.Persistence.Stores;

internal sealed class UserStore(SiNanDbContext dbContext) : IUserStore
{
    public Task<bool> AnyAsync(CancellationToken cancellationToken = default) =>
        dbContext.Users.AnyAsync(cancellationToken);

    public Task<User?> FindByUsernameAsync(string username, CancellationToken cancellationToken = default) =>
        dbContext.Users.FirstOrDefaultAsync(user => user.Username == username, cancellationToken);

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.Users.FirstOrDefaultAsync(user => user.Id == id, cancellationToken);

    public async Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken = default) =>
        await dbContext.Users.OrderBy(user => user.Username).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetRoleIdsAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await dbContext.UserRoles
            .Where(userRole => userRole.UserId == userId)
            .Select(userRole => userRole.RoleId)
            .ToListAsync(cancellationToken);

    public async Task SetRolesAsync(
        Guid userId,
        IReadOnlyCollection<Guid> roleIds,
        CancellationToken cancellationToken = default)
    {
        var existing = await dbContext.UserRoles
            .Where(userRole => userRole.UserId == userId)
            .ToListAsync(cancellationToken);

        dbContext.UserRoles.RemoveRange(existing);

        foreach (var roleId in roleIds.Distinct())
        {
            dbContext.UserRoles.Add(new UserRole(userId, roleId));
        }
    }

    public async Task AddAsync(User user, CancellationToken cancellationToken = default) =>
        await dbContext.Users.AddAsync(user, cancellationToken);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);
}

internal sealed class RoleStore(SiNanDbContext dbContext) : IRoleStore
{
    public Task<Role?> FindByNameAsync(string name, CancellationToken cancellationToken = default) =>
        dbContext.Roles
            .Include(role => role.Permissions)
            .FirstOrDefaultAsync(role => role.Name == name, cancellationToken);

    public Task<Role?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.Roles
            .Include(role => role.Permissions)
            .FirstOrDefaultAsync(role => role.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Role>> ListAsync(CancellationToken cancellationToken = default) =>
        await dbContext.Roles
            .Include(role => role.Permissions)
            .OrderBy(role => role.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyCollection<string>> GetPermissionCodesAsync(
        Guid roleId,
        CancellationToken cancellationToken = default) =>
        await dbContext.RolePermissions
            .Where(permission => permission.RoleId == roleId)
            .Select(permission => permission.PermissionCode)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(Role role, CancellationToken cancellationToken = default) =>
        await dbContext.Roles.AddAsync(role, cancellationToken);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);
}

internal sealed class AccessKeyStore(SiNanDbContext dbContext) : IAccessKeyStore
{
    public async Task AddAsync(AccessKey accessKey, CancellationToken cancellationToken = default) =>
        await dbContext.AccessKeys.AddAsync(accessKey, cancellationToken);

    public async Task<IReadOnlyList<AccessKey>> ListForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await dbContext.AccessKeys
            .Where(accessKey => accessKey.UserId == userId)
            .OrderBy(accessKey => accessKey.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
