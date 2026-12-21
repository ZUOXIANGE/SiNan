using SiNan.Application.Abstractions;
using SiNan.Domain.Governance;
using SiNan.Domain.Identity;

namespace SiNan.UnitTests.Authorization.Fakes;

internal sealed class FakeUserStore : IUserStore
{
    private readonly Dictionary<Guid, User> _users = new();
    private readonly Dictionary<Guid, List<Guid>> _userRoles = new();

    public void Add(User user) => _users[user.Id] = user;

    public void SetRoles(Guid userId, params Guid[] roleIds) => _userRoles[userId] = [.. roleIds];

    public Task<bool> AnyAsync(CancellationToken cancellationToken = default) => Task.FromResult(_users.Count > 0);

    public Task<User?> FindByUsernameAsync(string username, CancellationToken cancellationToken = default) =>
        Task.FromResult(_users.Values.FirstOrDefault(user => user.Username == username));

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_users.GetValueOrDefault(id));

    public Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<User>>(_users.Values.ToArray());

    public Task<IReadOnlyList<Guid>> GetRoleIdsAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Guid>>(_userRoles.GetValueOrDefault(userId) ?? []);

    public Task SetRolesAsync(Guid userId, IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken = default)
    {
        _userRoles[userId] = [.. roleIds];
        return Task.CompletedTask;
    }

    public Task AddAsync(User user, CancellationToken cancellationToken = default)
    {
        Add(user);
        return Task.CompletedTask;
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
}

internal sealed class FakeRoleStore : IRoleStore
{
    private readonly Dictionary<Guid, Role> _roles = new();

    public void Add(Role role) => _roles[role.Id] = role;

    public Task<Role?> FindByNameAsync(string name, CancellationToken cancellationToken = default) =>
        Task.FromResult(_roles.Values.FirstOrDefault(role => role.Name == name));

    public Task<Role?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_roles.GetValueOrDefault(id));

    public Task<IReadOnlyList<Role>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Role>>(_roles.Values.ToArray());

    public Task<IReadOnlyCollection<string>> GetPermissionCodesAsync(
        Guid roleId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyCollection<string>>(
            _roles.TryGetValue(roleId, out var role)
                ? role.Permissions.Select(permission => permission.PermissionCode).ToArray()
                : []);

    public Task AddAsync(Role role, CancellationToken cancellationToken = default)
    {
        Add(role);
        return Task.CompletedTask;
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
}

internal sealed class FakeGrantStore : IGrantStore
{
    private readonly List<ResourceGrant> _grants = [];

    public void Add(ResourceGrant grant) => _grants.Add(grant);

    public Task<IReadOnlyList<ResourceGrant>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ResourceGrant>>(_grants.ToArray());

    public Task<IReadOnlyList<ResourceGrant>> ListForSubjectsAsync(
        IReadOnlyCollection<(GrantSubjectType SubjectType, Guid SubjectId)> subjects,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ResourceGrant>>(_grants
            .Where(grant => subjects.Any(subject =>
                subject.SubjectType == grant.SubjectType && subject.SubjectId == grant.SubjectId))
            .ToArray());

    public Task AddAsync(ResourceGrant grant, CancellationToken cancellationToken = default)
    {
        Add(grant);
        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_grants.RemoveAll(grant => grant.Id == id) > 0);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
}
