using SiNan.Domain.Identity;

namespace SiNan.Application.Abstractions;

public interface IUserStore
{
    Task<bool> AnyAsync(CancellationToken cancellationToken = default);

    Task<User?> FindByUsernameAsync(string username, CancellationToken cancellationToken = default);

    Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> GetRoleIdsAsync(Guid userId, CancellationToken cancellationToken = default);

    Task SetRolesAsync(Guid userId, IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken = default);

    Task AddAsync(User user, CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IRoleStore
{
    Task<Role?> FindByNameAsync(string name, CancellationToken cancellationToken = default);

    Task<Role?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Role>> ListAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<string>> GetPermissionCodesAsync(Guid roleId, CancellationToken cancellationToken = default);

    Task AddAsync(Role role, CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IAccessKeyStore
{
    Task AddAsync(AccessKey accessKey, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AccessKey>> ListForUserAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
