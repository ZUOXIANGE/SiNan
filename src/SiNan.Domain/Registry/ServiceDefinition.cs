using SiNan.Domain.Primitives;

namespace SiNan.Domain.Registry;

/// <summary>
/// A service in the registry. A service is either ephemeral or persistent; the
/// flag constrains which instance kinds may be registered (Nacos rejects a
/// persistent instance on an ephemeral service).
/// </summary>
public sealed class ServiceDefinition : AggregateRoot<Guid>
{
    public const string DefaultGroup = "DEFAULT_GROUP";
    public const string DefaultCluster = "DEFAULT";
    public const string PublicNamespaceId = "public";

    private ServiceDefinition()
        : base(Guid.Empty)
    {
    }

    public ServiceDefinition(
        Guid id,
        string namespaceId,
        string groupName,
        string serviceName,
        bool isEphemeral,
        DateTimeOffset now)
        : base(id)
    {
        if (string.IsNullOrWhiteSpace(serviceName))
        {
            throw new DomainException("service.name_required", "Service name is required.");
        }

        NamespaceId = string.IsNullOrWhiteSpace(namespaceId) ? PublicNamespaceId : namespaceId.Trim();
        GroupName = string.IsNullOrWhiteSpace(groupName) ? DefaultGroup : groupName.Trim();
        ServiceName = serviceName.Trim();
        IsEphemeral = isEphemeral;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public string NamespaceId { get; private set; } = PublicNamespaceId;

    public string GroupName { get; private set; } = DefaultGroup;

    public string ServiceName { get; private set; } = string.Empty;

    public bool IsEphemeral { get; private set; }

    /// <summary>Health protection threshold; 0 disables protection.</summary>
    public double ProtectionThreshold { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Nacos style grouped name.</summary>
    public string GroupedName => $"{GroupName}@@{ServiceName}";

    /// <summary>Internal key used for state stores, events and subscriptions.</summary>
    public string ServiceKey => $"{NamespaceId}@@{GroupName}@@{ServiceName}";

    public void SetProtectionThreshold(double threshold, DateTimeOffset now)
    {
        if (threshold is < 0 or > 1)
        {
            throw new DomainException("service.invalid_threshold", "The protection threshold must be between 0 and 1.");
        }

        ProtectionThreshold = threshold;
        UpdatedAt = now;
    }

    public void EnsureInstanceKindAllowed(bool instanceIsEphemeral)
    {
        if (!instanceIsEphemeral && IsEphemeral)
        {
            throw new DomainException(
                "service.ephemeral_conflict",
                $"Current service {GroupedName} is ephemeral service, can't register persistent instance.");
        }
    }
}
