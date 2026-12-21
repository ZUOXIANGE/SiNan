using SiNan.Domain.Registry;

namespace SiNan.Application.Abstractions;

public sealed record InstanceActivityEntry(
    string ServiceKey,
    InstanceChangeType ChangeType,
    string? InstanceId,
    DateTimeOffset OccurredAt);

/// <summary>
/// Node local feed of the most recent instance changes. It backs the portal
/// overview; the registry event channel remains the source of truth for cross
/// node propagation, so the feed only reflects changes observed by this node.
/// </summary>
public interface IRecentInstanceActivity
{
    void Record(InstanceActivityEntry entry);

    IReadOnlyList<InstanceActivityEntry> GetRecent(int limit);
}
