using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SiNan.Application.Abstractions;
using SiNan.Domain.Configuration;

namespace SiNan.Infrastructure.Persistence.Stores;

internal sealed class ConfigStore(SiNanDbContext dbContext) : IConfigStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<ConfigScope?> FindScopeAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.ConfigScopes.FirstOrDefaultAsync(scope => scope.Id == id, cancellationToken);

    public Task<ConfigScope?> FindScopeNoTrackingAsync(Guid id, CancellationToken cancellationToken = default) =>
        dbContext.ConfigScopes.AsNoTracking().FirstOrDefaultAsync(scope => scope.Id == id, cancellationToken);

    public async Task ReloadScopeAsync(ConfigScope scope, CancellationToken cancellationToken = default) =>
        await dbContext.Entry(scope).ReloadAsync(cancellationToken);

    public Task<ConfigScope?> FindApolloScopeAsync(
        string appId,
        string environment,
        string cluster,
        string namespaceName,
        CancellationToken cancellationToken = default) =>
        dbContext.ConfigScopes.FirstOrDefaultAsync(
            scope => scope.Protocol == ConfigProtocol.Apollo
                     && scope.AppId == appId
                     && scope.Environment == environment
                     && scope.Cluster == cluster
                     && scope.NamespaceName != null
                     && scope.NamespaceName.ToLower() == namespaceName.ToLower(),
            cancellationToken);

    public Task<ConfigScope?> FindPublicApolloScopeAsync(
        string environment,
        string cluster,
        string namespaceName,
        string excludeAppId,
        CancellationToken cancellationToken = default) =>
        dbContext.ConfigScopes.FirstOrDefaultAsync(
            scope => scope.Protocol == ConfigProtocol.Apollo
                     && scope.IsPublic
                     && scope.Environment == environment
                     && scope.Cluster == cluster
                     && scope.NamespaceName != null
                     && scope.NamespaceName.ToLower() == namespaceName.ToLower()
                     && scope.AppId != excludeAppId,
            cancellationToken);

    public Task<ConfigScope?> FindNacosScopeAsync(
        string namespaceId,
        string group,
        string dataId,
        CancellationToken cancellationToken = default) =>
        dbContext.ConfigScopes.FirstOrDefaultAsync(
            scope => scope.Protocol == ConfigProtocol.Nacos
                     && scope.NamespaceId == namespaceId
                     && scope.Group == group
                     && scope.DataId == dataId,
            cancellationToken);

    public async Task<IReadOnlyList<ConfigScope>> ListScopesAsync(CancellationToken cancellationToken = default) =>
        await dbContext.ConfigScopes.OrderBy(scope => scope.CreatedAt).ToListAsync(cancellationToken);

    public async Task AddScopeAsync(ConfigScope scope, CancellationToken cancellationToken = default) =>
        await dbContext.ConfigScopes.AddAsync(scope, cancellationToken);

    public Task RemoveScopeAsync(ConfigScope scope, CancellationToken cancellationToken = default)
    {
        dbContext.ConfigScopes.Remove(scope);
        return Task.CompletedTask;
    }

    public async Task DeleteScopeDataAsync(Guid scopeId, CancellationToken cancellationToken = default)
    {
        await dbContext.ConfigItems.Where(item => item.ScopeId == scopeId).ExecuteDeleteAsync(cancellationToken);
        await dbContext.ConfigVersions.Where(version => version.ScopeId == scopeId).ExecuteDeleteAsync(cancellationToken);
        await dbContext.ConfigReleases.Where(release => release.ScopeId == scopeId).ExecuteDeleteAsync(cancellationToken);
        await dbContext.ConfigReleaseHistory.Where(history => history.ScopeId == scopeId).ExecuteDeleteAsync(cancellationToken);
        await dbContext.ConfigGrayRules.Where(rule => rule.ScopeId == scopeId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ConfigItem>> ListItemsAsync(Guid scopeId, CancellationToken cancellationToken = default) =>
        await dbContext.ConfigItems
            .Where(item => item.ScopeId == scopeId)
            .OrderBy(item => item.LineNumber)
            .ThenBy(item => item.Key)
            .ToListAsync(cancellationToken);

    public Task<int> CountItemsAsync(CancellationToken cancellationToken = default) =>
        dbContext.ConfigItems.CountAsync(cancellationToken);

    public Task<ConfigItem?> FindItemAsync(Guid scopeId, string key, CancellationToken cancellationToken = default) =>
        dbContext.ConfigItems.FirstOrDefaultAsync(item => item.ScopeId == scopeId && item.Key == key, cancellationToken);

    public Task<ConfigItem?> FindItemByIdAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        dbContext.ConfigItems.FirstOrDefaultAsync(item => item.Id == itemId, cancellationToken);

    public async Task AddItemAsync(ConfigItem item, CancellationToken cancellationToken = default) =>
        await dbContext.ConfigItems.AddAsync(item, cancellationToken);

    public Task RemoveItemAsync(ConfigItem item, CancellationToken cancellationToken = default)
    {
        dbContext.ConfigItems.Remove(item);
        return Task.CompletedTask;
    }

    public async Task AddVersionAsync(ConfigVersion version, CancellationToken cancellationToken = default)
    {
        await dbContext.ConfigVersions.AddAsync(version, cancellationToken);
        dbContext.Entry(version).Property("ItemsJson").CurrentValue = JsonSerializer.Serialize(version.Items, Json);
    }

    public async Task<IReadOnlyList<ConfigVersion>> ListVersionsAsync(Guid scopeId, CancellationToken cancellationToken = default)
    {
        var versions = await dbContext.ConfigVersions
            .Where(version => version.ScopeId == scopeId)
            .OrderByDescending(version => version.Version)
            .ToListAsync(cancellationToken);

        foreach (var version in versions)
        {
            Hydrate(version);
        }

        return versions;
    }

    public async Task<ConfigVersion?> FindVersionAsync(Guid scopeId, long version, CancellationToken cancellationToken = default)
    {
        var found = await dbContext.ConfigVersions
            .FirstOrDefaultAsync(item => item.ScopeId == scopeId && item.Version == version, cancellationToken);

        if (found is not null)
        {
            Hydrate(found);
        }

        return found;
    }

    public async Task AddReleaseAsync(ConfigRelease release, CancellationToken cancellationToken = default) =>
        await dbContext.ConfigReleases.AddAsync(release, cancellationToken);

    public Task<ConfigRelease?> FindLatestReleaseAsync(Guid scopeId, CancellationToken cancellationToken = default) =>
        dbContext.ConfigReleases
            .Where(release => release.ScopeId == scopeId && !release.IsAbandoned && release.BranchName == null)
            .OrderByDescending(release => release.Version)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ConfigRelease?> FindLatestBranchReleaseAsync(
        Guid scopeId,
        string branchName,
        CancellationToken cancellationToken = default) =>
        dbContext.ConfigReleases
            .Where(release => release.ScopeId == scopeId && !release.IsAbandoned && release.BranchName == branchName)
            .OrderByDescending(release => release.Version)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ConfigRelease?> FindReleaseByKeyAsync(
        Guid scopeId,
        string releaseKey,
        CancellationToken cancellationToken = default) =>
        dbContext.ConfigReleases.FirstOrDefaultAsync(
            release => release.ScopeId == scopeId && release.ReleaseKey == releaseKey,
            cancellationToken);

    public Task<ConfigRelease?> FindReleaseByIdAsync(Guid releaseId, CancellationToken cancellationToken = default) =>
        dbContext.ConfigReleases.FirstOrDefaultAsync(release => release.Id == releaseId, cancellationToken);

    public async Task<IReadOnlyList<ConfigRelease>> ListReleasesAsync(Guid scopeId, CancellationToken cancellationToken = default) =>
        await dbContext.ConfigReleases
            .Where(release => release.ScopeId == scopeId)
            .OrderByDescending(release => release.Version)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ConfigRelease>> ListRecentReleasesAsync(
        int limit,
        CancellationToken cancellationToken = default) =>
        await dbContext.ConfigReleases
            .OrderByDescending(release => release.PublishedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task AddHistoryAsync(ConfigReleaseHistory history, CancellationToken cancellationToken = default) =>
        await dbContext.ConfigReleaseHistory.AddAsync(history, cancellationToken);

    public async Task<IReadOnlyList<ConfigReleaseHistory>> ListHistoryAsync(
        Guid scopeId,
        CancellationToken cancellationToken = default) =>
        await dbContext.ConfigReleaseHistory
            .Where(history => history.ScopeId == scopeId)
            .OrderByDescending(history => history.OccurredAt)
            .ToListAsync(cancellationToken);

    public Task<ConfigGrayRule?> FindGrayRuleAsync(
        Guid scopeId,
        string branchName,
        CancellationToken cancellationToken = default) =>
        dbContext.ConfigGrayRules.FirstOrDefaultAsync(
            rule => rule.ScopeId == scopeId && rule.BranchName == branchName,
            cancellationToken);

    public async Task<IReadOnlyList<ConfigGrayRule>> ListGrayRulesAsync(
        Guid scopeId,
        CancellationToken cancellationToken = default) =>
        await dbContext.ConfigGrayRules
            .Where(rule => rule.ScopeId == scopeId)
            .OrderBy(rule => rule.BranchName)
            .ToListAsync(cancellationToken);

    public async Task AddGrayRuleAsync(ConfigGrayRule rule, CancellationToken cancellationToken = default) =>
        await dbContext.ConfigGrayRules.AddAsync(rule, cancellationToken);

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrencyConflictException("The configuration scope was modified concurrently.", exception);
        }
        catch (DbUpdateException exception) when (IsVersionConflict(exception))
        {
            // Two nodes computed the same NextVersion before either committed.
            throw new ConcurrencyConflictException("The configuration scope was modified concurrently.", exception);
        }
    }

    private static bool IsVersionConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: "23505",
            ConstraintName: "IX_versions_ScopeId_Version"
        };

    private void Hydrate(ConfigVersion version)
    {
        var itemsJson = dbContext.Entry(version).Property("ItemsJson").CurrentValue as string;

        if (string.IsNullOrWhiteSpace(itemsJson))
        {
            version.RestoreItems([]);
            return;
        }

        var items = JsonSerializer.Deserialize<ConfigVersionItem[]>(itemsJson, Json) ?? [];
        version.RestoreItems(items);
    }
}
