using SiNan.Domain.Configuration;

namespace SiNan.Application.Abstractions;

/// <summary>
/// Persistence port for the configuration domain. Implementations must keep the
/// scope, version, release, history and outbox writes inside one transaction.
/// </summary>
public interface IConfigStore
{
    Task<ConfigScope?> FindScopeAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Reads a scope without attaching it to the change tracker (e.g. for authorization).</summary>
    Task<ConfigScope?> FindScopeNoTrackingAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Refreshes a tracked scope from the database before allocating a new version.</summary>
    Task ReloadScopeAsync(ConfigScope scope, CancellationToken cancellationToken = default);

    Task<ConfigScope?> FindApolloScopeAsync(
        string appId,
        string environment,
        string cluster,
        string namespaceName,
        CancellationToken cancellationToken = default);

    Task<ConfigScope?> FindPublicApolloScopeAsync(
        string environment,
        string cluster,
        string namespaceName,
        string excludeAppId,
        CancellationToken cancellationToken = default);

    Task<ConfigScope?> FindNacosScopeAsync(
        string namespaceId,
        string group,
        string dataId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConfigScope>> ListScopesAsync(CancellationToken cancellationToken = default);

    Task AddScopeAsync(ConfigScope scope, CancellationToken cancellationToken = default);

    Task RemoveScopeAsync(ConfigScope scope, CancellationToken cancellationToken = default);

    Task DeleteScopeDataAsync(Guid scopeId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConfigItem>> ListItemsAsync(Guid scopeId, CancellationToken cancellationToken = default);

    Task<int> CountItemsAsync(CancellationToken cancellationToken = default);

    Task<ConfigItem?> FindItemAsync(Guid scopeId, string key, CancellationToken cancellationToken = default);

    Task<ConfigItem?> FindItemByIdAsync(Guid itemId, CancellationToken cancellationToken = default);

    Task AddItemAsync(ConfigItem item, CancellationToken cancellationToken = default);

    Task RemoveItemAsync(ConfigItem item, CancellationToken cancellationToken = default);

    Task AddVersionAsync(ConfigVersion version, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConfigVersion>> ListVersionsAsync(Guid scopeId, CancellationToken cancellationToken = default);

    Task<ConfigVersion?> FindVersionAsync(Guid scopeId, long version, CancellationToken cancellationToken = default);

    Task AddReleaseAsync(ConfigRelease release, CancellationToken cancellationToken = default);

    Task<ConfigRelease?> FindLatestReleaseAsync(Guid scopeId, CancellationToken cancellationToken = default);

    Task<ConfigRelease?> FindLatestBranchReleaseAsync(
        Guid scopeId,
        string branchName,
        CancellationToken cancellationToken = default);

    Task<ConfigRelease?> FindReleaseByKeyAsync(Guid scopeId, string releaseKey, CancellationToken cancellationToken = default);

    Task<ConfigRelease?> FindReleaseByIdAsync(Guid releaseId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConfigRelease>> ListReleasesAsync(Guid scopeId, CancellationToken cancellationToken = default);

    /// <summary>Releases across every scope, newest first. Used by the portal overview.</summary>
    Task<IReadOnlyList<ConfigRelease>> ListRecentReleasesAsync(int limit, CancellationToken cancellationToken = default);

    Task AddHistoryAsync(ConfigReleaseHistory history, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConfigReleaseHistory>> ListHistoryAsync(Guid scopeId, CancellationToken cancellationToken = default);

    Task<ConfigGrayRule?> FindGrayRuleAsync(Guid scopeId, string branchName, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConfigGrayRule>> ListGrayRulesAsync(Guid scopeId, CancellationToken cancellationToken = default);

    Task AddGrayRuleAsync(ConfigGrayRule rule, CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
