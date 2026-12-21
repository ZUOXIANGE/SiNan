using SiNan.Application.Abstractions;
using SiNan.Domain.Configuration;

namespace SiNan.Application.Configuration;

public sealed record ApolloConfigResult(
    bool Found,
    string AppId,
    string Cluster,
    string NamespaceName,
    IReadOnlyDictionary<string, string> Configurations,
    string ReleaseKey);

public sealed record ApolloWatchKey(string ApolloKey, string InternalKey, long? NotificationId);

public sealed record ApolloNamespaceState(string NamespaceName, IReadOnlyList<ApolloWatchKey> Keys)
{
    public long? LatestNotificationId
    {
        get
        {
            var ids = Keys.Where(key => key.NotificationId.HasValue).Select(key => key.NotificationId!.Value).ToArray();
            return ids.Length == 0 ? null : ids.Max();
        }
    }
}

/// <summary>
/// Read side used by the Apollo adapter: cluster fallback, public namespace
/// resolution, gray release selection and long polling state. The adapter only
/// maps protocol parameters onto these queries and formats the responses.
/// </summary>
public sealed class ApolloConfigQueryService(IConfigStore store)
{
    public Task<ConfigScope?> FindScopeAsync(
        string appId,
        string environment,
        string cluster,
        string namespaceName,
        CancellationToken cancellationToken = default) =>
        store.FindApolloScopeAsync(
            appId,
            environment,
            cluster,
            ApolloKeys.NormalizeNamespace(namespaceName),
            cancellationToken);

    public async Task<IReadOnlyList<ConfigScope>> ListScopesAsync(
        string environment,
        string? appId,
        CancellationToken cancellationToken = default)
    {
        var scopes = await store.ListScopesAsync(cancellationToken);

        return scopes
            .Where(scope => scope.Protocol == ConfigProtocol.Apollo
                            && scope.Environment == environment
                            && (appId is null || scope.AppId == appId))
            .ToArray();
    }

    public async Task<ApolloConfigResult> LoadAsync(
        string appId,
        string environment,
        string cluster,
        string namespaceName,
        string? dataCenter,
        string? clientIp,
        string? clientLabel,
        CancellationToken cancellationToken = default)
    {
        var normalized = ApolloKeys.NormalizeNamespace(namespaceName);
        var clusters = BuildClusterChain(cluster, dataCenter);

        var own = await FindOwnAsync(appId, environment, clusters, normalized, cancellationToken);
        var publicScope = await FindPublicAsync(environment, clusters, normalized, appId, cancellationToken);

        var releases = new List<(ConfigScope Scope, ConfigRelease Release)>();

        if (publicScope is not null)
        {
            var publicRelease = await ResolveReleaseAsync(publicScope, appId, clientIp, clientLabel, cancellationToken);
            if (publicRelease is not null)
            {
                releases.Add((publicScope, publicRelease));
            }
        }

        if (own is not null)
        {
            var ownRelease = await ResolveReleaseAsync(own, appId, clientIp, clientLabel, cancellationToken);
            if (ownRelease is not null)
            {
                releases.Add((own, ownRelease));
            }
        }

        if (releases.Count == 0)
        {
            return new ApolloConfigResult(false, appId, cluster, namespaceName, new Dictionary<string, string>(), string.Empty);
        }

        var configurations = new Dictionary<string, string>(StringComparer.Ordinal);

        // The application's own release overrides the public namespace release.
        foreach (var (_, release) in releases)
        {
            foreach (var pair in ParseConfigurations(release.ConfigurationsJson))
            {
                configurations[pair.Key] = pair.Value;
            }
        }

        var primary = releases[^1];
        var releaseKey = string.Join('+', releases.Select(item => item.Release.ReleaseKey));

        return new ApolloConfigResult(
            true,
            appId,
            primary.Scope.Cluster ?? cluster,
            namespaceName,
            configurations,
            releaseKey);
    }

    public async Task<IReadOnlyList<ApolloNamespaceState>> GetNotificationStateAsync(
        string appId,
        string environment,
        string cluster,
        IReadOnlyCollection<string> namespaces,
        string? dataCenter,
        CancellationToken cancellationToken = default)
    {
        var clusters = BuildClusterChain(cluster, dataCenter);
        var states = new List<ApolloNamespaceState>(namespaces.Count);

        foreach (var namespaceName in namespaces)
        {
            var normalized = ApolloKeys.NormalizeNamespace(namespaceName);
            var keys = new List<ApolloWatchKey>();
            var ownsNamespace = false;

            foreach (var candidate in clusters)
            {
                var scope = await store.FindApolloScopeAsync(appId, environment, candidate, normalized, cancellationToken);
                ownsNamespace |= scope is not null;

                keys.Add(new ApolloWatchKey(
                    ApolloKeys.Protocol(appId, candidate, normalized),
                    ApolloKeys.Internal(environment, appId, candidate, normalized),
                    scope is { LatestVersion: > 0 } ? scope.LatestVersion : null));
            }

            if (!ownsNamespace)
            {
                var publicScope = await FindPublicAsync(environment, clusters, normalized, appId, cancellationToken);

                if (publicScope?.AppId is { Length: > 0 } publicAppId)
                {
                    foreach (var candidate in clusters)
                    {
                        var scope = candidate == publicScope.Cluster ? publicScope : null;
                        keys.Add(new ApolloWatchKey(
                            ApolloKeys.Protocol(publicAppId, candidate, normalized),
                            ApolloKeys.Internal(environment, publicAppId, candidate, normalized),
                            scope is { LatestVersion: > 0 } ? scope.LatestVersion : null));
                    }
                }
            }

            states.Add(new ApolloNamespaceState(namespaceName, keys));
        }

        return states;
    }

    private async Task<ConfigScope?> FindOwnAsync(
        string appId,
        string environment,
        IReadOnlyList<string> clusters,
        string namespaceName,
        CancellationToken cancellationToken)
    {
        foreach (var candidate in clusters)
        {
            var scope = await store.FindApolloScopeAsync(appId, environment, candidate, namespaceName, cancellationToken);
            if (scope is not null)
            {
                return scope;
            }
        }

        return null;
    }

    private async Task<ConfigScope?> FindPublicAsync(
        string environment,
        IReadOnlyList<string> clusters,
        string namespaceName,
        string excludeAppId,
        CancellationToken cancellationToken)
    {
        foreach (var candidate in clusters)
        {
            var scope = await store.FindPublicApolloScopeAsync(environment, candidate, namespaceName, excludeAppId, cancellationToken);
            if (scope is not null)
            {
                return scope;
            }
        }

        return null;
    }

    private async Task<ConfigRelease?> ResolveReleaseAsync(
        ConfigScope scope,
        string clientAppId,
        string? clientIp,
        string? clientLabel,
        CancellationToken cancellationToken)
    {
        var rules = await store.ListGrayRulesAsync(scope.Id, cancellationToken);
        var matching = rules.FirstOrDefault(rule => rule.Matches(clientAppId, clientIp, clientLabel));

        if (matching is not null)
        {
            var branchRelease = await store.FindLatestBranchReleaseAsync(scope.Id, matching.BranchName, cancellationToken);
            if (branchRelease is not null)
            {
                return branchRelease;
            }
        }

        return await store.FindLatestReleaseAsync(scope.Id, cancellationToken);
    }

    private static IReadOnlyList<string> BuildClusterChain(string cluster, string? dataCenter)
    {
        var chain = new List<string>();

        if (!string.IsNullOrWhiteSpace(cluster))
        {
            chain.Add(cluster.Trim());
        }

        if (!string.IsNullOrWhiteSpace(dataCenter)
            && !chain.Contains(dataCenter.Trim(), StringComparer.Ordinal))
        {
            chain.Add(dataCenter.Trim());
        }

        if (!chain.Contains(ConfigScope.DefaultCluster, StringComparer.Ordinal))
        {
            chain.Add(ConfigScope.DefaultCluster);
        }

        return chain;
    }

    private static IReadOnlyDictionary<string, string> ParseConfigurations(string? configurationsJson)
    {
        if (string.IsNullOrWhiteSpace(configurationsJson))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(configurationsJson)
               ?? new Dictionary<string, string>(StringComparer.Ordinal);
    }
}
