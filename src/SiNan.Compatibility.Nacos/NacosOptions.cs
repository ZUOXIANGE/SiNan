namespace SiNan.Compatibility.Nacos;

/// <summary>
/// Nacos adapter settings. The adapter serves the Nacos 3.x client API only:
/// gRPC (<c>Request.request</c> and <c>BiRequestStream.requestBiStream</c>) and the
/// HTTP client endpoints under <c>/{ContextPath}/v3/client/**</c> plus the
/// authentication endpoints.
/// </summary>
public sealed class NacosOptions
{
    public const string SectionName = "Nacos";

    public string ContextPath { get; set; } = "nacos";

    /// <summary>Nacos 3.3 enables authentication by default; keep it enabled.</summary>
    public bool AuthEnabled { get; set; } = true;

    public int GrpcPortOffset { get; set; } = 1000;

    /// <summary>Maximum simultaneous gRPC client connections per node (R11).</summary>
    public int MaxConnections { get; set; } = 10_000;

    /// <summary>Maximum configuration listeners on one connection (R11).</summary>
    public int MaxListenersPerConnection { get; set; } = 500;

    /// <summary>Maximum service subscriptions on one connection (R11).</summary>
    public int MaxSubscriptionsPerConnection { get; set; } = 500;

    /// <summary>Maximum ephemeral instances registered by one connection (R11).</summary>
    public int MaxRegisteredInstancesPerConnection { get; set; } = 5_000;

    /// <summary>
    /// Bounded push queue per connection. Pushes carry the current state, so a
    /// full queue drops the oldest pending push rather than blocking the event
    /// loop or growing memory without bound (R11).
    /// </summary>
    public int PushQueueCapacity { get; set; } = 64;
}
