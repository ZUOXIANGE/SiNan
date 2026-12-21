namespace SiNan.Domain.Primitives;

/// <summary>
/// Marker for domain events raised inside an aggregate.
/// </summary>
public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}
