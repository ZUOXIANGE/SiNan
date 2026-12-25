using SiNan.Application.Abstractions;
using SiNan.Domain.Audit;
using SiNan.Domain.Configuration;
using SiNan.Domain.Governance;
using SiNan.Domain.Identity;
using SiNan.Domain.Registry;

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

internal sealed class DisabledConfigStore : IConfigStore
{
    public Task<ConfigScope?> FindScopeAsync(Guid id, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ConfigScope?> FindScopeNoTrackingAsync(Guid id, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task ReloadScopeAsync(ConfigScope scope, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ConfigScope?> FindApolloScopeAsync(string appId, string environment, string cluster, string namespaceName, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ConfigScope?> FindPublicApolloScopeAsync(string environment, string cluster, string namespaceName, string excludeAppId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ConfigScope?> FindNacosScopeAsync(string namespaceId, string group, string dataId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<ConfigScope>> ListScopesAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddScopeAsync(ConfigScope scope, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task RemoveScopeAsync(ConfigScope scope, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task DeleteScopeDataAsync(Guid scopeId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<ConfigItem>> ListItemsAsync(Guid scopeId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<int> CountItemsAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ConfigItem?> FindItemAsync(Guid scopeId, string key, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ConfigItem?> FindItemByIdAsync(Guid itemId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddItemAsync(ConfigItem item, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task RemoveItemAsync(ConfigItem item, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddVersionAsync(ConfigVersion version, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<ConfigVersion>> ListVersionsAsync(Guid scopeId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ConfigVersion?> FindVersionAsync(Guid scopeId, long version, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddReleaseAsync(ConfigRelease release, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ConfigRelease?> FindLatestReleaseAsync(Guid scopeId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ConfigRelease?> FindLatestBranchReleaseAsync(Guid scopeId, string branchName, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ConfigRelease?> FindReleaseByKeyAsync(Guid scopeId, string releaseKey, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ConfigRelease?> FindReleaseByIdAsync(Guid releaseId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<ConfigRelease>> ListReleasesAsync(Guid scopeId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<ConfigRelease>> ListRecentReleasesAsync(int limit, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddHistoryAsync(ConfigReleaseHistory history, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<ConfigReleaseHistory>> ListHistoryAsync(Guid scopeId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ConfigGrayRule?> FindGrayRuleAsync(Guid scopeId, string branchName, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<ConfigGrayRule>> ListGrayRulesAsync(Guid scopeId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddGrayRuleAsync(ConfigGrayRule rule, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();
}

internal sealed class DisabledServiceStore : IServiceStore
{
    public Task<ServiceDefinition?> FindServiceAsync(Guid id, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ServiceDefinition?> FindServiceAsync(string namespaceId, string groupName, string serviceName, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<ServiceDefinition>> ListServicesAsync(string? namespaceId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddServiceAsync(ServiceDefinition service, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task RemoveServiceAsync(ServiceDefinition service, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<ServiceInstance>> ListPersistentInstancesAsync(Guid serviceId, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<(int Online, int Offline)> CountPersistentInstancesAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<ServiceInstance?> FindPersistentInstanceAsync(Guid serviceId, string ip, int port, string clusterName, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddPersistentInstanceAsync(ServiceInstance instance, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task RemovePersistentInstanceAsync(ServiceInstance instance, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();
}

internal sealed class DisabledApprovalStore : IApprovalStore
{
    public Task<ApprovalRequest?> FindAsync(Guid id, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<IReadOnlyList<ApprovalRequest>> ListAsync(ApprovalStatus? status, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task AddAsync(ApprovalRequest request, CancellationToken cancellationToken = default) => throw DisabledStore.Create();

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => throw DisabledStore.Create();
}
