using System.Text.Json;
using SiNan.Application.Abstractions;
using SiNan.Domain.Configuration;
using SiNan.Shared.Diagnostics;
using SiNan.Shared.Events;
using SiNan.Shared.Results;

namespace SiNan.Application.Configuration;

public sealed record ConfigScopeSummary(
    Guid Id,
    ConfigProtocol Protocol,
    string? AppId,
    string? Environment,
    string? Cluster,
    string? NamespaceName,
    string? NamespaceId,
    string? Group,
    string? DataId,
    ConfigFormat Format,
    string NotificationKey,
    long LatestVersion,
    DateTimeOffset CreatedAt);

public sealed record ConfigItemSummary(
    Guid Id,
    string Key,
    string Value,
    ConfigItemType Type,
    string Comment,
    int LineNumber,
    string UpdatedBy,
    DateTimeOffset UpdatedAt);

public sealed record ConfigReleaseSummary(
    Guid Id,
    Guid ScopeId,
    long Version,
    string ReleaseKey,
    string Name,
    string Comment,
    string? ConfigurationsJson,
    string? Content,
    string? Md5,
    bool IsAbandoned,
    string PublishedBy,
    DateTimeOffset PublishedAt);

public sealed record ConfigHistorySummary(
    Guid Id,
    Guid ReleaseId,
    Guid? PreviousReleaseId,
    ReleaseOperation Operation,
    string OperationContext,
    string Operator,
    DateTimeOffset OccurredAt);

public sealed record GrayRuleSummary(
    Guid Id,
    Guid ScopeId,
    string BranchName,
    NamespaceBranchStatus BranchStatus,
    IReadOnlyList<GrayReleaseRuleItem> Rules,
    Guid? ReleaseId,
    string UpdatedBy,
    DateTimeOffset UpdatedAt);

public sealed record NacosConfigView(
    string DataId,
    string Group,
    string NamespaceId,
    string? Content,
    string? Md5,
    string ContentType,
    long LastModified);

public sealed record RecentConfigChange(
    Guid ScopeId,
    ConfigProtocol Protocol,
    string DisplayName,
    long Version,
    string ReleaseName,
    string? BranchName,
    string PublishedBy,
    DateTimeOffset PublishedAt);

/// <summary>
/// Configuration use cases. Publishing writes the version, release, history and
/// outbox event in one transaction; readers see the new release immediately
/// after the commit and subscribers are notified afterwards.
/// </summary>
public sealed class ConfigService(
    IConfigStore store,
    IOutboxWriter outbox,
    IConfigCache cache,
    IConfigChangeNotifier notifier,
    INodeIdentity nodeIdentity,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<Result<Guid>> CreateApolloScopeAsync(
        string appId,
        string environment,
        string cluster,
        string namespaceName,
        ConfigFormat format,
        bool isPublic = false,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "config.scope.create",
            () => CreateApolloScopeCoreAsync(appId, environment, cluster, namespaceName, format, isPublic, cancellationToken),
            ("config.protocol", "Apollo"),
            ("config.app_id", appId),
            ("config.environment", environment),
            ("config.namespace", namespaceName));

    private async Task<Result<Guid>> CreateApolloScopeCoreAsync(
        string appId,
        string environment,
        string cluster,
        string namespaceName,
        ConfigFormat format,
        bool isPublic = false,
        CancellationToken cancellationToken = default)
    {
        var normalizedCluster = string.IsNullOrWhiteSpace(cluster) ? ConfigScope.DefaultCluster : cluster.Trim();

        if (await store.FindApolloScopeAsync(appId, environment, normalizedCluster, namespaceName, cancellationToken) is not null)
        {
            return Result<Guid>.Failure(Error.Conflict("config.scope_exists", "The scope already exists."));
        }

        var scope = ConfigScope.CreateApollo(
            Guid.NewGuid(),
            appId,
            environment,
            normalizedCluster,
            namespaceName,
            format,
            timeProvider.GetUtcNow(),
            isPublic);

        await store.AddScopeAsync(scope, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(scope.Id);
    }

    public Task<Result<Guid>> CreateNacosScopeAsync(
        string namespaceId,
        string group,
        string dataId,
        ConfigFormat format,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "config.scope.create",
            () => CreateNacosScopeCoreAsync(namespaceId, group, dataId, format, cancellationToken),
            ("config.protocol", "Nacos"),
            ("config.namespace_id", namespaceId),
            ("config.group", group),
            ("config.data_id", dataId));

    private async Task<Result<Guid>> CreateNacosScopeCoreAsync(
        string namespaceId,
        string group,
        string dataId,
        ConfigFormat format,
        CancellationToken cancellationToken = default)
    {
        var normalizedNamespace = string.IsNullOrWhiteSpace(namespaceId) ? ConfigScope.PublicNamespaceId : namespaceId.Trim();
        var normalizedGroup = string.IsNullOrWhiteSpace(group) ? ConfigScope.DefaultGroup : group.Trim();

        if (await store.FindNacosScopeAsync(normalizedNamespace, normalizedGroup, dataId, cancellationToken) is not null)
        {
            return Result<Guid>.Failure(Error.Conflict("config.scope_exists", "The scope already exists."));
        }

        var scope = ConfigScope.CreateNacos(
            Guid.NewGuid(),
            normalizedNamespace,
            normalizedGroup,
            dataId,
            format,
            timeProvider.GetUtcNow());

        await store.AddScopeAsync(scope, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(scope.Id);
    }

    public async Task<IReadOnlyList<ConfigScopeSummary>> ListScopesAsync(CancellationToken cancellationToken = default)
    {
        var scopes = await store.ListScopesAsync(cancellationToken);
        return scopes.Select(ToSummary).ToArray();
    }

    public async Task<Result<ConfigScopeSummary>> GetScopeAsync(Guid scopeId, CancellationToken cancellationToken = default)
    {
        var scope = await store.FindScopeAsync(scopeId, cancellationToken);
        return scope is null
            ? Result<ConfigScopeSummary>.Failure(Error.NotFound("config.scope_not_found", "The scope does not exist."))
            : Result<ConfigScopeSummary>.Success(ToSummary(scope));
    }

    public Task<Result<ConfigItemSummary>> UpsertItemAsync(
        Guid scopeId,
        string key,
        string value,
        ConfigItemType type,
        string comment,
        string updatedBy,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "config.item.upsert",
            () => UpsertItemCoreAsync(scopeId, key, value, type, comment, updatedBy, cancellationToken),
            ("config.scope_id", scopeId),
            ("config.key", key));

    private async Task<Result<ConfigItemSummary>> UpsertItemCoreAsync(
        Guid scopeId,
        string key,
        string value,
        ConfigItemType type,
        string comment,
        string updatedBy,
        CancellationToken cancellationToken = default)
    {
        var scope = await store.FindScopeAsync(scopeId, cancellationToken);
        if (scope is null)
        {
            return Result<ConfigItemSummary>.Failure(Error.NotFound("config.scope_not_found", "The scope does not exist."));
        }

        if (scope.Protocol != ConfigProtocol.Apollo)
        {
            return Result<ConfigItemSummary>.Failure(
                Error.Validation("config.items_not_supported", "Key/value items are only supported for Apollo scopes."));
        }

        var now = timeProvider.GetUtcNow();
        var existing = await store.FindItemAsync(scopeId, key, cancellationToken);

        if (existing is null)
        {
            var items = await store.ListItemsAsync(scopeId, cancellationToken);
            var lineNumber = items.Count == 0 ? 1 : items.Max(item => item.LineNumber) + 1;
            var item = new ConfigItem(Guid.NewGuid(), scopeId, key, value, type, comment, lineNumber, updatedBy, now);
            await store.AddItemAsync(item, cancellationToken);
            await store.SaveChangesAsync(cancellationToken);
            return Result<ConfigItemSummary>.Success(ToSummary(item));
        }

        existing.Update(value, type, comment, existing.LineNumber, updatedBy, now);
        await store.SaveChangesAsync(cancellationToken);
        return Result<ConfigItemSummary>.Success(ToSummary(existing));
    }

    public async Task<Result> DeleteItemAsync(Guid scopeId, string key, CancellationToken cancellationToken = default)
    {
        var item = await store.FindItemAsync(scopeId, key, cancellationToken);
        if (item is null)
        {
            return Result.Failure(Error.NotFound("config.item_not_found", "The item does not exist."));
        }

        await store.RemoveItemAsync(item, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<ConfigItemSummary>> UpdateItemByIdAsync(
        Guid itemId,
        string value,
        ConfigItemType type,
        string comment,
        string updatedBy,
        CancellationToken cancellationToken = default)
    {
        var item = await store.FindItemByIdAsync(itemId, cancellationToken);
        if (item is null)
        {
            return Result<ConfigItemSummary>.Failure(Error.NotFound("config.item_not_found", "The item does not exist."));
        }

        item.Update(value, type, comment, item.LineNumber, updatedBy, timeProvider.GetUtcNow());
        await store.SaveChangesAsync(cancellationToken);
        return Result<ConfigItemSummary>.Success(ToSummary(item));
    }

    public async Task<Result> DeleteItemByIdAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        var item = await store.FindItemByIdAsync(itemId, cancellationToken);
        if (item is null)
        {
            return Result.Failure(Error.NotFound("config.item_not_found", "The item does not exist."));
        }

        await store.RemoveItemAsync(item, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<ConfigReleaseSummary>> RollbackToReleaseAsync(
        Guid releaseId,
        string comment,
        string publishedBy,
        CancellationToken cancellationToken = default)
    {
        var target = await store.FindReleaseByIdAsync(releaseId, cancellationToken);
        if (target is null)
        {
            return Result<ConfigReleaseSummary>.Failure(
                Error.NotFound("config.release_not_found", "The release does not exist."));
        }

        return await RollbackAsync(target.ScopeId, target.Version, comment, publishedBy, cancellationToken);
    }

    public async Task<IReadOnlyList<ConfigItemSummary>> ListItemsAsync(Guid scopeId, CancellationToken cancellationToken = default)
    {
        var items = await store.ListItemsAsync(scopeId, cancellationToken);
        return items.Select(ToSummary).ToArray();
    }

    public Task<Result> SetDraftContentAsync(
        Guid scopeId,
        string content,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "config.content.set",
            () => SetDraftContentCoreAsync(scopeId, content, cancellationToken),
            ("config.scope_id", scopeId),
            ("config.content_length", content.Length));

    private async Task<Result> SetDraftContentCoreAsync(
        Guid scopeId,
        string content,
        CancellationToken cancellationToken = default)
    {
        var scope = await store.FindScopeAsync(scopeId, cancellationToken);
        if (scope is null)
        {
            return Result.Failure(Error.NotFound("config.scope_not_found", "The scope does not exist."));
        }

        if (scope.Protocol != ConfigProtocol.Nacos)
        {
            return Result.Failure(
                Error.Validation("config.content_not_supported", "Raw content is only supported for Nacos scopes."));
        }

        scope.SetDraftContent(content, timeProvider.GetUtcNow());
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// Striped in-process gates serialise version allocation per scope; the retry
    /// loop covers the remaining cross-node race when two hosts compute the same
    /// NextVersion before either commits (load test: 12.6 Config Publish).
    /// </summary>
    private static readonly SemaphoreSlim[] PublishGates =
        Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    public Task<Result<ConfigReleaseSummary>> PublishAsync(
        Guid scopeId,
        string name,
        string comment,
        string publishedBy,
        string? branchName = null,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "config.publish",
            async () =>
            {
                var gate = PublishGates[Math.Abs(scopeId.GetHashCode() % PublishGates.Length)];
                for (var attempt = 0; attempt < 5; attempt++)
                {
                    await gate.WaitAsync(cancellationToken);
                    try
                    {
                        var result = await PublishCoreAsync(
                            scopeId, name, comment, publishedBy, branchName, cancellationToken);
                        if (result.IsSuccess)
                        {
                            SiNanMetrics.ConfigPublishCount.Add(1);
                            return result;
                        }

                        if (result.Error.Code != "config.concurrent_modification" || attempt == 4)
                        {
                            return result;
                        }
                    }
                    finally
                    {
                        gate.Release();
                    }
                }

                return Result<ConfigReleaseSummary>.Failure(
                    Error.Conflict("config.concurrent_modification", "The configuration scope was modified concurrently."));
            },
            ("config.scope_id", scopeId),
            ("config.branch", branchName),
            ("config.published_by", publishedBy));

    private async Task<Result<ConfigReleaseSummary>> PublishCoreAsync(
        Guid scopeId,
        string name,
        string comment,
        string publishedBy,
        string? branchName = null,
        CancellationToken cancellationToken = default)
    {
        var scope = await store.FindScopeAsync(scopeId, cancellationToken);
        if (scope is null)
        {
            return Result<ConfigReleaseSummary>.Failure(Error.NotFound("config.scope_not_found", "The scope does not exist."));
        }

        // The request's change tracker may already hold a stale scope loaded
        // before the per-scope gate was acquired (for example by the authorization
        // filter). Refresh LatestVersion and the concurrency token before allocating.
        await store.ReloadScopeAsync(scope, cancellationToken);

        ConfigGrayRule? grayRule = null;
        if (!string.IsNullOrWhiteSpace(branchName))
        {
            grayRule = await store.FindGrayRuleAsync(scopeId, branchName, cancellationToken);

            if (grayRule is null || grayRule.BranchStatus != NamespaceBranchStatus.Active)
            {
                return Result<ConfigReleaseSummary>.Failure(
                    Error.NotFound("config.branch_not_found", "The gray branch does not exist or was abandoned."));
            }
        }

        var now = timeProvider.GetUtcNow();
        ConfigVersion version;
        string? configurationsJson = null;

        if (scope.Protocol == ConfigProtocol.Apollo)
        {
            var items = await store.ListItemsAsync(scopeId, cancellationToken);
            if (items.Count == 0)
            {
                return Result<ConfigReleaseSummary>.Failure(
                    Error.Validation("config.empty_release", "A release requires at least one configuration item."));
            }

            var versionItems = items
                .Select(item => new ConfigVersionItem(item.Key, item.Value, item.Type, item.Comment, item.LineNumber))
                .ToArray();

            version = ConfigVersion.FromItems(
                Guid.NewGuid(),
                scopeId,
                scope.NextVersion(now),
                scope.Format,
                versionItems,
                comment,
                publishedBy,
                now);

            configurationsJson = JsonSerializer.Serialize(
                versionItems.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal),
                Json);
        }
        else
        {
            if (scope.DraftContent is null)
            {
                return Result<ConfigReleaseSummary>.Failure(
                    Error.Validation("config.content_required", "The scope has no draft content to publish."));
            }

            version = ConfigVersion.FromContent(
                Guid.NewGuid(),
                scopeId,
                scope.NextVersion(now),
                scope.Format,
                scope.DraftContent,
                tag: null,
                comment,
                publishedBy,
                now);
        }

        var previousRelease = await store.FindLatestReleaseAsync(scopeId, cancellationToken);

        var release = new ConfigRelease(
            Guid.NewGuid(),
            scopeId,
            version.Id,
            version.Version,
            BuildReleaseKey(scope, version.Version, now),
            name,
            comment,
            configurationsJson,
            version.Content,
            version.Md5,
            publishedBy,
            now,
            branchName);

        var history = new ConfigReleaseHistory(
            Guid.NewGuid(),
            scopeId,
            release.Id,
            previousRelease?.Id,
            grayRule is null ? ReleaseOperation.Publish : ReleaseOperation.GrayPublish,
            JsonSerializer.Serialize(new { version = version.Version, itemCount = version.Items.Count }, Json),
            publishedBy,
            now);

        try
        {
            await store.AddVersionAsync(version, cancellationToken);
            await store.AddReleaseAsync(release, cancellationToken);
            await store.AddHistoryAsync(history, cancellationToken);

            grayRule?.UpdateRules(grayRule.GetRules(), release.Id, publishedBy, now);

            // The outbox writer flushes the pending changes, so the scope update,
            // version, release, history and event commit in a single transaction.
            await outbox.EnqueueAsync(
                new SiNanEvent(
                    Guid.NewGuid().ToString("n"),
                    grayRule is null ? "configuration.published" : "configuration.gray_published",
                    scope.Protocol.ToString(),
                    scope.NotificationKey,
                    version.Version,
                    now,
                    $"SiNan.Configuration@{nodeIdentity.NodeId}",
                    null,
                    JsonSerializer.Serialize(
                        new
                        {
                            scopeId,
                            notificationKey = scope.NotificationKey,
                            notificationKeys = scope.GetNotificationKeys().ToArray(),
                            version = version.Version,
                            releaseId = release.Id
                        },
                        Json)),
                cancellationToken);
        }
        catch (ConcurrencyConflictException exception)
        {
            return Result<ConfigReleaseSummary>.Failure(
                Error.Conflict("config.concurrent_modification", exception.Message));
        }

        await NotifyAsync(scope, release, now, cancellationToken);
        return Result<ConfigReleaseSummary>.Success(ToSummary(release));
    }

    public Task<Result<ConfigReleaseSummary>> RollbackAsync(
        Guid scopeId,
        long targetVersion,
        string comment,
        string publishedBy,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "config.rollback",
            async () =>
            {
                var result = await RollbackCoreAsync(scopeId, targetVersion, comment, publishedBy, cancellationToken);

                if (result.IsSuccess)
                {
                    SiNanMetrics.ConfigPublishCount.Add(1);
                }

                return result;
            },
            ("config.scope_id", scopeId),
            ("config.target_version", targetVersion));

    private async Task<Result<ConfigReleaseSummary>> RollbackCoreAsync(
        Guid scopeId,
        long targetVersion,
        string comment,
        string publishedBy,
        CancellationToken cancellationToken = default)
    {
        var scope = await store.FindScopeAsync(scopeId, cancellationToken);
        if (scope is null)
        {
            return Result<ConfigReleaseSummary>.Failure(Error.NotFound("config.scope_not_found", "The scope does not exist."));
        }

        await store.ReloadScopeAsync(scope, cancellationToken);

        var target = await store.FindVersionAsync(scopeId, targetVersion, cancellationToken);
        if (target is null)
        {
            return Result<ConfigReleaseSummary>.Failure(
                Error.NotFound("config.version_not_found", $"Version {targetVersion} does not exist."));
        }

        var now = timeProvider.GetUtcNow();
        var newVersion = scope.NextVersion(now);

        string? configurationsJson = null;
        if (scope.Protocol == ConfigProtocol.Apollo)
        {
            configurationsJson = JsonSerializer.Serialize(
                target.Items.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal),
                Json);
        }

        var previousRelease = await store.FindLatestReleaseAsync(scopeId, cancellationToken);

        var release = new ConfigRelease(
            Guid.NewGuid(),
            scopeId,
            target.Id,
            newVersion,
            BuildReleaseKey(scope, newVersion, now),
            $"rollback-to-{targetVersion}",
            comment,
            configurationsJson,
            target.Content,
            target.Md5,
            publishedBy,
            now);

        var history = new ConfigReleaseHistory(
            Guid.NewGuid(),
            scopeId,
            release.Id,
            previousRelease?.Id,
            ReleaseOperation.Rollback,
            JsonSerializer.Serialize(new { targetVersion, version = newVersion }, Json),
            publishedBy,
            now);

        try
        {
            await store.AddReleaseAsync(release, cancellationToken);
            await store.AddHistoryAsync(history, cancellationToken);

            await outbox.EnqueueAsync(
                new SiNanEvent(
                    Guid.NewGuid().ToString("n"),
                    "configuration.rolled_back",
                    scope.Protocol.ToString(),
                    scope.NotificationKey,
                    newVersion,
                    now,
                    $"SiNan.Configuration@{nodeIdentity.NodeId}",
                    null,
                    JsonSerializer.Serialize(
                        new
                        {
                            scopeId,
                            notificationKey = scope.NotificationKey,
                            notificationKeys = scope.GetNotificationKeys().ToArray(),
                            version = newVersion,
                            releaseId = release.Id,
                            targetVersion
                        },
                        Json)),
                cancellationToken);
        }
        catch (ConcurrencyConflictException exception)
        {
            return Result<ConfigReleaseSummary>.Failure(
                Error.Conflict("config.concurrent_modification", exception.Message));
        }

        await NotifyAsync(scope, release, now, cancellationToken);
        return Result<ConfigReleaseSummary>.Success(ToSummary(release));
    }

    public async Task<IReadOnlyList<ConfigReleaseSummary>> ListReleasesAsync(
        Guid scopeId,
        CancellationToken cancellationToken = default)
    {
        var releases = await store.ListReleasesAsync(scopeId, cancellationToken);
        return releases.Select(ToSummary).ToArray();
    }

    public async Task<IReadOnlyList<ConfigHistorySummary>> ListHistoryAsync(
        Guid scopeId,
        CancellationToken cancellationToken = default)
    {
        var history = await store.ListHistoryAsync(scopeId, cancellationToken);
        return history
            .Select(entry => new ConfigHistorySummary(
                entry.Id,
                entry.ReleaseId,
                entry.PreviousReleaseId,
                entry.Operation,
                entry.OperationContext,
                entry.Operator,
                entry.OccurredAt))
            .ToArray();
    }

    public Task<int> CountItemsAsync(CancellationToken cancellationToken = default) =>
        store.CountItemsAsync(cancellationToken);

    /// <summary>
    /// Most recent releases across every scope, newest first. Scopes that were
    /// deleted after the release was written are skipped.
    /// </summary>
    public async Task<IReadOnlyList<RecentConfigChange>> ListRecentChangesAsync(
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
        {
            return [];
        }

        var scopes = await store.ListScopesAsync(cancellationToken);
        var byId = scopes.ToDictionary(scope => scope.Id);
        var releases = await store.ListRecentReleasesAsync(limit, cancellationToken);

        return releases
            .Where(release => byId.ContainsKey(release.ScopeId))
            .Select(release =>
            {
                var scope = byId[release.ScopeId];
                return new RecentConfigChange(
                    scope.Id,
                    scope.Protocol,
                    DescribeScope(scope),
                    release.Version,
                    release.Name,
                    release.BranchName,
                    release.PublishedBy,
                    release.PublishedAt);
            })
            .ToArray();
    }

    /// <summary>Human readable coordinates of a scope, used by the portal.</summary>
    public static string DescribeScope(ConfigScope scope) => scope.Protocol == ConfigProtocol.Apollo
        ? $"{scope.AppId} / {scope.Environment} / {scope.Cluster} / {scope.NamespaceName}"
        : $"{scope.NamespaceId} / {scope.Group} / {scope.DataId}";

    /// <summary>Human readable coordinates of a scope summary.</summary>
    public static string DescribeScope(ConfigScopeSummary scope) => scope.Protocol == ConfigProtocol.Apollo
        ? $"{scope.AppId} / {scope.Environment} / {scope.Cluster} / {scope.NamespaceName}"
        : $"{scope.NamespaceId} / {scope.Group} / {scope.DataId}";

    public async Task<Result<ConfigReleaseSummary>> GetLatestReleaseAsync(
        Guid scopeId,
        CancellationToken cancellationToken = default)
    {
        if (cache.TryGetLatestRelease(scopeId, out var cached) && cached is not null)
        {
            return Result<ConfigReleaseSummary>.Success(ToSummary(cached));
        }

        var release = await store.FindLatestReleaseAsync(scopeId, cancellationToken);
        if (release is null)
        {
            return Result<ConfigReleaseSummary>.Failure(
                Error.NotFound("config.release_not_found", "The scope has no release."));
        }

        cache.SetLatestRelease(release);
        return Result<ConfigReleaseSummary>.Success(ToSummary(release));
    }

    public Task<Result> DeleteScopeAsync(Guid scopeId, CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "config.scope.delete",
            () => DeleteScopeCoreAsync(scopeId, cancellationToken),
            ("config.scope_id", scopeId));

    private async Task<Result> DeleteScopeCoreAsync(Guid scopeId, CancellationToken cancellationToken = default)
    {
        var scope = await store.FindScopeAsync(scopeId, cancellationToken);
        if (scope is null)
        {
            return Result.Failure(Error.NotFound("config.scope_not_found", "The scope does not exist."));
        }

        await store.DeleteScopeDataAsync(scopeId, cancellationToken);
        await store.RemoveScopeAsync(scope, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);

        cache.Invalidate(scopeId);

        var now = timeProvider.GetUtcNow();
        foreach (var key in scope.GetNotificationKeys().Distinct(StringComparer.Ordinal))
        {
            await notifier.PublishAsync(
                new ConfigChangeNotification(scopeId, key, scope.LatestVersion + 1, Guid.Empty, now),
                cancellationToken);
        }

        await outbox.EnqueueAsync(
            new SiNanEvent(
                Guid.NewGuid().ToString("n"),
                "configuration.deleted",
                scope.Protocol.ToString(),
                scope.NotificationKey,
                scope.LatestVersion + 1,
                now,
                $"SiNan.Configuration@{nodeIdentity.NodeId}",
                null,
                JsonSerializer.Serialize(
                    new
                    {
                        scopeId,
                        notificationKey = scope.NotificationKey,
                        notificationKeys = scope.GetNotificationKeys().ToArray(),
                        version = scope.LatestVersion + 1,
                        releaseId = Guid.Empty
                    },
                    Json)),
            cancellationToken);

        return Result.Success();
    }

    public Task<Result<NacosConfigView>> GetNacosConfigAsync(
        string namespaceId,
        string group,
        string dataId,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "config.nacos.get",
            async () =>
            {
                SiNanMetrics.ConfigFetchCount.Add(1);
                return await GetNacosConfigCoreAsync(namespaceId, group, dataId, cancellationToken);
            },
            ("config.namespace_id", namespaceId),
            ("config.group", group),
            ("config.data_id", dataId));

    private async Task<Result<NacosConfigView>> GetNacosConfigCoreAsync(
        string namespaceId,
        string group,
        string dataId,
        CancellationToken cancellationToken = default)
    {
        var scope = await store.FindNacosScopeAsync(namespaceId, group, dataId, cancellationToken);
        if (scope is null)
        {
            return Result<NacosConfigView>.Failure(
                Error.NotFound("config.not_found", "config data not exist"));
        }

        var release = await store.FindLatestReleaseAsync(scope.Id, cancellationToken);
        if (release is null)
        {
            return Result<NacosConfigView>.Failure(
                Error.NotFound("config.not_found", "config data not exist"));
        }

        return Result<NacosConfigView>.Success(new NacosConfigView(
            dataId,
            group,
            namespaceId,
            release.Content,
            release.Md5,
            scope.Format.ToString().ToLowerInvariant(),
            release.PublishedAt.ToUnixTimeMilliseconds()));
    }

    public Task<Result<Guid>> PublishNacosConfigAsync(
        string namespaceId,
        string group,
        string dataId,
        string content,
        string? type,
        string publishedBy,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "config.nacos.publish",
            async () =>
            {
                var result = await PublishNacosConfigCoreAsync(namespaceId, group, dataId, content, type, publishedBy, cancellationToken);

                if (result.IsSuccess)
                {
                    SiNanMetrics.ConfigPublishCount.Add(1);
                }

                return result;
            },
            ("config.namespace_id", namespaceId),
            ("config.group", group),
            ("config.data_id", dataId),
            ("config.content_length", content.Length));

    private async Task<Result<Guid>> PublishNacosConfigCoreAsync(
        string namespaceId,
        string group,
        string dataId,
        string content,
        string? type,
        string publishedBy,
        CancellationToken cancellationToken = default)
    {
        var scope = await store.FindNacosScopeAsync(namespaceId, group, dataId, cancellationToken);

        if (scope is null)
        {
            var format = Enum.TryParse<ConfigFormat>(type, ignoreCase: true, out var parsed)
                ? parsed
                : ConfigFormat.Text;

            var created = await CreateNacosScopeAsync(namespaceId, group, dataId, format, cancellationToken);
            if (!created.IsSuccess)
            {
                return created;
            }

            scope = await store.FindScopeAsync(created.Value, cancellationToken);
        }

        if (scope is null)
        {
            return Result<Guid>.Failure(Error.NotFound("config.scope_not_found", "The scope does not exist."));
        }

        var draft = await SetDraftContentAsync(scope.Id, content, cancellationToken);
        if (!draft.IsSuccess)
        {
            return Result<Guid>.Failure(draft.Error);
        }

        var publish = await PublishAsync(scope.Id, "nacos-publish", string.Empty, publishedBy, null, cancellationToken);
        return publish.IsSuccess
            ? Result<Guid>.Success(publish.Value.Id)
            : Result<Guid>.Failure(publish.Error);
    }

    public Task<Result> RemoveNacosConfigAsync(
        string namespaceId,
        string group,
        string dataId,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "config.nacos.remove",
            () => RemoveNacosConfigCoreAsync(namespaceId, group, dataId, cancellationToken),
            ("config.namespace_id", namespaceId),
            ("config.group", group),
            ("config.data_id", dataId));

    private async Task<Result> RemoveNacosConfigCoreAsync(
        string namespaceId,
        string group,
        string dataId,
        CancellationToken cancellationToken = default)
    {
        var scope = await store.FindNacosScopeAsync(namespaceId, group, dataId, cancellationToken);
        return scope is null
            ? Result.Failure(Error.NotFound("config.not_found", "config data not exist"))
            : await DeleteScopeAsync(scope.Id, cancellationToken);
    }

    public async Task<Result<Guid>> CreateBranchAsync(
        Guid scopeId,
        string branchName,
        IReadOnlyList<GrayReleaseRuleItem> rules,
        string updatedBy,
        CancellationToken cancellationToken = default)
    {
        var scope = await store.FindScopeAsync(scopeId, cancellationToken);
        if (scope is null)
        {
            return Result<Guid>.Failure(Error.NotFound("config.scope_not_found", "The scope does not exist."));
        }

        if (scope.Protocol != ConfigProtocol.Apollo)
        {
            return Result<Guid>.Failure(
                Error.Validation("config.gray_not_supported", "Gray release is only supported for Apollo scopes."));
        }

        if (await store.FindGrayRuleAsync(scopeId, branchName, cancellationToken) is not null)
        {
            return Result<Guid>.Failure(Error.Conflict("config.branch_exists", "The gray branch already exists."));
        }

        var rule = new ConfigGrayRule(
            Guid.NewGuid(),
            scopeId,
            branchName,
            rules,
            releaseId: null,
            updatedBy,
            timeProvider.GetUtcNow());

        await store.AddGrayRuleAsync(rule, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(rule.Id);
    }

    public async Task<Result> UpdateGrayRuleAsync(
        Guid scopeId,
        string branchName,
        IReadOnlyList<GrayReleaseRuleItem> rules,
        string updatedBy,
        CancellationToken cancellationToken = default)
    {
        var rule = await store.FindGrayRuleAsync(scopeId, branchName, cancellationToken);
        if (rule is null || rule.BranchStatus != NamespaceBranchStatus.Active)
        {
            return Result.Failure(Error.NotFound("config.branch_not_found", "The gray branch does not exist or was abandoned."));
        }

        rule.UpdateRules(rules, rule.ReleaseId, updatedBy, timeProvider.GetUtcNow());
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> AbandonBranchAsync(
        Guid scopeId,
        string branchName,
        string updatedBy,
        CancellationToken cancellationToken = default)
    {
        var rule = await store.FindGrayRuleAsync(scopeId, branchName, cancellationToken);
        if (rule is null || rule.BranchStatus != NamespaceBranchStatus.Active)
        {
            return Result.Failure(Error.NotFound("config.branch_not_found", "The gray branch does not exist or was abandoned."));
        }

        rule.Abandon(updatedBy, timeProvider.GetUtcNow());
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<GrayRuleSummary>> GetGrayRuleAsync(
        Guid scopeId,
        string branchName,
        CancellationToken cancellationToken = default)
    {
        var rule = await store.FindGrayRuleAsync(scopeId, branchName, cancellationToken);
        return rule is null
            ? Result<GrayRuleSummary>.Failure(Error.NotFound("config.branch_not_found", "The gray branch does not exist."))
            : Result<GrayRuleSummary>.Success(ToSummary(rule));
    }

    public async Task<IReadOnlyList<GrayRuleSummary>> ListBranchesAsync(
        Guid scopeId,
        CancellationToken cancellationToken = default)
    {
        var rules = await store.ListGrayRulesAsync(scopeId, cancellationToken);
        return rules.Select(ToSummary).ToArray();
    }

    private async Task NotifyAsync(
        ConfigScope scope,
        ConfigRelease release,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        cache.Invalidate(scope.Id);
        cache.SetLatestRelease(release);

        var notification = new ConfigChangeNotification(
            scope.Id,
            scope.NotificationKey,
            release.Version,
            release.Id,
            now);

        foreach (var key in scope.GetNotificationKeys().Distinct(StringComparer.Ordinal))
        {
            SiNanMetrics.ConfigChangeNotificationCount.Add(1);
            await notifier.PublishAsync(
                notification with { NotificationKey = key },
                cancellationToken);
        }
    }

    private static string BuildReleaseKey(ConfigScope scope, long version, DateTimeOffset now) =>
        $"{scope.NotificationKey}+{version}+{now.ToUnixTimeMilliseconds()}";

    private static ConfigScopeSummary ToSummary(ConfigScope scope) => new(
        scope.Id,
        scope.Protocol,
        scope.AppId,
        scope.Environment,
        scope.Cluster,
        scope.NamespaceName,
        scope.NamespaceId,
        scope.Group,
        scope.DataId,
        scope.Format,
        scope.NotificationKey,
        scope.LatestVersion,
        scope.CreatedAt);

    private static ConfigItemSummary ToSummary(ConfigItem item) => new(
        item.Id,
        item.Key,
        item.Value,
        item.Type,
        item.Comment,
        item.LineNumber,
        item.UpdatedBy,
        item.UpdatedAt);

    private static ConfigReleaseSummary ToSummary(ConfigRelease release) => new(
        release.Id,
        release.ScopeId,
        release.Version,
        release.ReleaseKey,
        release.Name,
        release.Comment,
        release.ConfigurationsJson,
        release.Content,
        release.Md5,
        release.IsAbandoned,
        release.PublishedBy,
        release.PublishedAt);

    private static GrayRuleSummary ToSummary(ConfigGrayRule rule) => new(
        rule.Id,
        rule.ScopeId,
        rule.BranchName,
        rule.BranchStatus,
        rule.GetRules(),
        rule.ReleaseId,
        rule.UpdatedBy,
        rule.UpdatedAt);
}
