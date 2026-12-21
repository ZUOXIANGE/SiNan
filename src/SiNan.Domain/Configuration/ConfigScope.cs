using SiNan.Domain.Primitives;

namespace SiNan.Domain.Configuration;

/// <summary>
/// A configuration container. Apollo scopes are addressed by app id, environment,
/// cluster and namespace; Nacos scopes by namespace id (tenant), group and data id.
/// Both coordinate systems are preserved verbatim, and each scope exposes the
/// watch keys its protocol uses for change notification.
/// </summary>
public sealed class ConfigScope : AggregateRoot<Guid>
{
    public const string DefaultCluster = "default";
    public const string DefaultGroup = "DEFAULT_GROUP";
    public const string PublicNamespaceId = "public";

    private ConfigScope()
        : base(Guid.Empty)
    {
    }

    private ConfigScope(Guid id, ConfigProtocol protocol, ConfigFormat format, DateTimeOffset now)
        : base(id)
    {
        Protocol = protocol;
        Format = format;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public ConfigProtocol Protocol { get; private set; }

    public string? AppId { get; private set; }

    public string? Environment { get; private set; }

    public string? Cluster { get; private set; }

    public string? NamespaceName { get; private set; }

    public string? NamespaceId { get; private set; }

    public string? Group { get; private set; }

    public string? DataId { get; private set; }

    public ConfigFormat Format { get; private set; }

    /// <summary>Raw working copy content (Nacos style scopes).</summary>
    public string? DraftContent { get; private set; }

    public long LatestVersion { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>
    /// Optimistic concurrency token. The persistence layer maps it to the
    /// PostgreSQL system column xmin, which changes on every row update.
    /// </summary>
    public uint RowVersion { get; private set; }

    public static ConfigScope CreateApollo(
        Guid id,
        string appId,
        string environment,
        string cluster,
        string namespaceName,
        ConfigFormat format,
        DateTimeOffset now)
    {
        var scope = new ConfigScope(id, ConfigProtocol.Apollo, format, now)
        {
            AppId = Require(appId, "scope.app_id_required"),
            Environment = Require(environment, "scope.environment_required"),
            Cluster = string.IsNullOrWhiteSpace(cluster) ? DefaultCluster : cluster.Trim(),
            NamespaceName = Require(namespaceName, "scope.namespace_required")
        };

        return scope;
    }

    public static ConfigScope CreateNacos(
        Guid id,
        string namespaceId,
        string group,
        string dataId,
        ConfigFormat format,
        DateTimeOffset now)
    {
        var scope = new ConfigScope(id, ConfigProtocol.Nacos, format, now)
        {
            NamespaceId = string.IsNullOrWhiteSpace(namespaceId) ? PublicNamespaceId : namespaceId.Trim(),
            Group = string.IsNullOrWhiteSpace(group) ? DefaultGroup : group.Trim(),
            DataId = Require(dataId, "scope.data_id_required")
        };

        return scope;
    }

    /// <summary>
    /// Primary notification key. Apollo uses the release message key, Nacos the
    /// group key; adapters derive additional watch key variants from the
    /// coordinates (data center and default cluster variants for Apollo).
    /// </summary>
    public string NotificationKey => Protocol == ConfigProtocol.Apollo
        ? $"{AppId}+{Cluster}+{NamespaceName}"
        : $"{DataId}+{Group}+{NamespaceId}";

    public IEnumerable<string> GetWatchKeys()
    {
        if (Protocol == ConfigProtocol.Apollo)
        {
            if (!string.Equals(Cluster, DefaultCluster, StringComparison.Ordinal))
            {
                yield return $"{AppId}+{Cluster}+{NamespaceName}";
            }

            yield return $"{AppId}+{DefaultCluster}+{NamespaceName}";
            yield break;
        }

        yield return NotificationKey;
    }

    public void SetDraftContent(string? content, DateTimeOffset now)
    {
        DraftContent = content;
        UpdatedAt = now;
    }

    public long NextVersion(DateTimeOffset now)
    {
        LatestVersion++;
        UpdatedAt = now;
        return LatestVersion;
    }

    /// <summary>
    /// Identifier used for resource level authorization: Apollo scopes are
    /// authorized per application, Nacos scopes per namespace.
    /// </summary>
    public (Governance.ResourceType ResourceType, string ResourceId) GetAuthorizationResource() =>
        Protocol == ConfigProtocol.Apollo
            ? (Governance.ResourceType.App, AppId ?? string.Empty)
            : (Governance.ResourceType.Namespace, NamespaceId ?? PublicNamespaceId);

    private static string Require(string value, string code) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new DomainException(code, "The value is required.")
            : value.Trim();
}
