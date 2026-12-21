namespace SiNan.Domain.Registry;

public enum InstanceChangeType
{
    Registered = 0,
    Updated = 1,
    Deregistered = 2,
    Expired = 3,
    HealthChanged = 4
}

/// <summary>
/// Change notification for a service. Subscribers receive it and then read the
/// current instance list, which keeps pushes small and makes recovery trivial.
/// </summary>
public sealed record InstanceChangeEvent(
    Guid ServiceId,
    string ServiceKey,
    InstanceChangeType ChangeType,
    string? InstanceId,
    DateTimeOffset OccurredAt);
