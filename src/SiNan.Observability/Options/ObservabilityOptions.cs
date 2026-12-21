namespace SiNan.Observability.Options;

/// <summary>
/// Observability switches. Metric labels must stay low cardinality: AppId, DataId
/// and service names must never be used as metric dimensions (see ADR-0003 and
/// docs/project/risks.md R12). All three signals (traces, metrics, logs) are
/// exported over OTLP to the collector, which forwards them to OpenObserve
/// (see ADR-0012).
/// </summary>
public sealed class ObservabilityOptions
{
    public const string SectionName = "Observability";

    public string ServiceName { get; set; } = "SiNan";

    public string? OtlpEndpoint { get; set; }

    public bool TracingEnabled { get; set; } = true;

    public bool MetricsEnabled { get; set; } = true;

    public bool LogsEnabled { get; set; } = true;

    /// <summary>
    /// Base URL of the OpenObserve deployment, used by the portal to link to the
    /// dashboards that hold the exported metrics, logs and traces (ADR-0012).
    /// </summary>
    public string? OpenObserveUrl { get; set; }

    public string? OpenObserveOrganization { get; set; }
}
