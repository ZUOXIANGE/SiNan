using SiNan.Domain.Primitives;

namespace SiNan.Domain.Registry;

/// <summary>
/// A service instance. Ephemeral instances live in the high frequency state
/// store and expire without heartbeat; persistent instances live in the database
/// and are health checked actively.
/// </summary>
public sealed class ServiceInstance : Entity<Guid>
{
    private ServiceInstance()
        : base(Guid.Empty)
    {
    }

    public ServiceInstance(
        Guid id,
        Guid serviceId,
        string ip,
        int port,
        double weight,
        bool healthy,
        bool enabled,
        bool ephemeral,
        string clusterName,
        IReadOnlyDictionary<string, string> metadata,
        DateTimeOffset now)
        : base(id)
    {
        if (string.IsNullOrWhiteSpace(ip))
        {
            throw new DomainException("instance.ip_required", "Instance IP is required.");
        }

        if (port is <= 0 or > 65535)
        {
            throw new DomainException("instance.invalid_port", "Instance port must be between 1 and 65535.");
        }

        if (weight is < 0 or > 10000)
        {
            throw new DomainException("instance.invalid_weight", "Instance weight must be between 0 and 10000.");
        }

        ServiceId = serviceId;
        Ip = ip.Trim();
        Port = port;
        Weight = weight;
        Healthy = healthy;
        Enabled = enabled;
        Ephemeral = ephemeral;
        ClusterName = string.IsNullOrWhiteSpace(clusterName) ? ServiceDefinition.DefaultCluster : clusterName.Trim();
        Metadata = new Dictionary<string, string>(metadata ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid ServiceId { get; private set; }

    public string Ip { get; private set; } = string.Empty;

    public int Port { get; private set; }

    public double Weight { get; private set; }

    public bool Healthy { get; private set; }

    public bool Enabled { get; private set; }

    public bool Ephemeral { get; private set; }

    public string ClusterName { get; private set; } = ServiceDefinition.DefaultCluster;

    public Dictionary<string, string> Metadata { get; private set; } = new(StringComparer.Ordinal);

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Nacos style instance id: ip#port#clusterName#groupName@@serviceName.</summary>
    public string BuildInstanceId(ServiceDefinition service) =>
        $"{Ip}#{Port}#{ClusterName}#{service.GroupedName}";

    public void Update(
        double weight,
        bool enabled,
        string clusterName,
        IReadOnlyDictionary<string, string> metadata,
        DateTimeOffset now)
    {
        if (weight is < 0 or > 10000)
        {
            throw new DomainException("instance.invalid_weight", "Instance weight must be between 0 and 10000.");
        }

        Weight = weight;
        Enabled = enabled;
        ClusterName = string.IsNullOrWhiteSpace(clusterName) ? ClusterName : clusterName.Trim();
        Metadata = new Dictionary<string, string>(metadata ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        UpdatedAt = now;
    }

    public void SetHealthy(bool healthy, DateTimeOffset now)
    {
        Healthy = healthy;
        UpdatedAt = now;
    }
}
