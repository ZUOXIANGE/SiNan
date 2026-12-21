using SiNan.Application.Abstractions;
using SiNan.Domain.Audit;
using SiNan.Domain.Governance;
using SiNan.Domain.Identity;

namespace SiNan.Infrastructure.Persistence.Stores;

/// <summary>
/// Store implementations used when the database is disabled. They keep the host
/// constructible (for example in hermetic tests) and fail loudly when a
/// persistence backed operation is attempted.
/// </summary>
internal static class DisabledStore
{
    public static InvalidOperationException Create() =>
        new("The database is disabled (Infrastructure:Database:Enabled=false); this operation requires persistence.");
}

internal sealed class DisabledUserStore : IUserStore
{
    public Task<bool> AnyAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<User?> FindByUsernameAsync(string username, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<Guid>> GetRoleIdsAsync(Guid userId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task SetRolesAsync(Guid userId, IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddAsync(User user, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();
}

internal sealed class DisabledRoleStore : IRoleStore
{
    public Task<Role?> FindByNameAsync(string name, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<Role?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<Role>> ListAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyCollection<string>> GetPermissionCodesAsync(Guid roleId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddAsync(Role role, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();
}

internal sealed class DisabledAccessKeyStore : IAccessKeyStore
{
    public Task AddAsync(AccessKey accessKey, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<AccessKey>> ListForUserAsync(Guid userId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();
}

internal sealed class DisabledGrantStore : IGrantStore
{
    public Task<IReadOnlyList<ResourceGrant>> ListAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<ResourceGrant>> ListForSubjectsAsync(
        IReadOnlyCollection<(GrantSubjectType SubjectType, Guid SubjectId)> subjects,
        CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddAsync(ResourceGrant grant, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();
}

internal sealed class DisabledAuditStore : IAuditStore
{
    public Task<IReadOnlyList<AuditEntry>> QueryAsync(AuditQuery query, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddAsync(AuditEntry entry, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();
}
