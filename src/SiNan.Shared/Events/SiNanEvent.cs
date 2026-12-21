namespace SiNan.Shared.Events;

/// <summary>
/// Platform integration event envelope.
/// Configuration and registry events must use distinct <see cref="EventType"/>
/// values and separate channels; see ADR-0002 and ADR-0003.
/// </summary>
public sealed record SiNanEvent(
    string EventId,
    string EventType,
    string Namespace,
    string ResourceId,
    long Version,
    DateTimeOffset Timestamp,
    string Source,
    string? CorrelationId,
    string Payload)
{
    /// <summary>Configuration domain event prefix.</summary>
    public const string ConfigurationPrefix = "configuration.";

    /// <summary>Registry domain event prefix.</summary>
    public const string RegistryPrefix = "registry.";

    public bool IsConfigurationEvent =>
        EventType.StartsWith(ConfigurationPrefix, StringComparison.Ordinal);

    public bool IsRegistryEvent =>
        EventType.StartsWith(RegistryPrefix, StringComparison.Ordinal);
}
