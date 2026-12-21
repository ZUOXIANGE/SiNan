using System.Text.Json;
using SiNan.Application.Abstractions;
using SiNan.Domain.Configuration;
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

    public async Task<Result<Guid>> CreateApolloScopeAsync(
        string appId,
        string environment,
        string cluster,
        string namespaceName,
        ConfigFormat format,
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
            timeProvider.GetUtcNow());

        await store.AddScopeAsync(scope, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(scope.Id);
    }

    public async Task<Result<Guid>> CreateNacosScopeAsync(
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

    public async Task<Result<ConfigItemSummary>> UpsertItemAsync(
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

    public async Task<IReadOnlyList<ConfigItemSummary>> ListItemsAsync(Guid scopeId, CancellationToken cancellationToken = default)
    {
        var items = await store.ListItemsAsync(scopeId, cancellationToken);
        return items.Select(ToSummary).ToArray();
    }

    public async Task<Result> SetDraftContentAsync(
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

    public async Task<Result<ConfigReleaseSummary>> PublishAsync(
        Guid scopeId,
        string name,
        string comment,
        string publishedBy,
        CancellationToken cancellationToken = default)
    {
        var scope = await store.FindScopeAsync(scopeId, cancellationToken);
        if (scope is null)
        {
            return Result<ConfigReleaseSummary>.Failure(Error.NotFound("config.scope_not_found", "The scope does not exist."));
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
            now);

        var history = new ConfigReleaseHistory(
            Guid.NewGuid(),
            scopeId,
            release.Id,
            previousRelease?.Id,
            ReleaseOperation.Publish,
            JsonSerializer.Serialize(new { version = version.Version, itemCount = version.Items.Count }, Json),
            publishedBy,
            now);

        try
        {
            await store.AddVersionAsync(version, cancellationToken);
            await store.AddReleaseAsync(release, cancellationToken);
            await store.AddHistoryAsync(history, cancellationToken);

            // The outbox writer flushes the pending changes, so the scope update,
            // version, release, history and event commit in a single transaction.
            await outbox.EnqueueAsync(
                new SiNanEvent(
                    Guid.NewGuid().ToString("n"),
                    "configuration.published",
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

    public async Task<Result<ConfigReleaseSummary>> RollbackAsync(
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

    private async Task NotifyAsync(
        ConfigScope scope,
        ConfigRelease release,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        cache.Invalidate(scope.Id);
        cache.SetLatestRelease(release);

        await notifier.PublishAsync(
            new ConfigChangeNotification(scope.Id, scope.NotificationKey, release.Version, release.Id, now),
            cancellationToken);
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
}
