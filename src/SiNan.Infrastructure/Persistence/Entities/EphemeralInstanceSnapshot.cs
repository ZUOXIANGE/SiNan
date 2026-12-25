namespace SiNan.Infrastructure.Persistence.Entities;

/// <summary>
/// Durable snapshot of one live ephemeral instance. Rewritten periodically from
/// Redis so that discovery can survive a Redis outage (risk R5).
/// </summary>
public sealed class EphemeralInstanceSnapshot
{
    public string ServiceKey { get; set; } = string.Empty;

    public string InstanceId { get; set; } = string.Empty;

    public string Payload { get; set; } = string.Empty;

    public long ExpiresAtUnixMs { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
