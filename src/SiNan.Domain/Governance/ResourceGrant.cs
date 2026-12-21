using SiNan.Domain.Primitives;

namespace SiNan.Domain.Governance;

public enum GrantSubjectType
{
    User = 0,
    Role = 1
}

public enum ResourceType
{
    Global = 0,
    Namespace = 1,
    Group = 2,
    App = 3,
    Service = 4
}

/// <summary>
/// Actions that can be granted on a resource. The actions are independent on
/// purpose: holding <see cref="Edit"/> never implies <see cref="Publish"/>,
/// <see cref="Rollback"/> or <see cref="Delete"/> (design document, section 6.4).
/// Only <see cref="Manage"/> covers every action.
/// </summary>
[Flags]
public enum GrantAction
{
    None = 0,
    View = 1,
    Edit = 2,
    Publish = 4,
    Rollback = 8,
    Delete = 16,
    Manage = 32
}

/// <summary>
/// Resource level authorization grant for a user or a role.
/// </summary>
public sealed class ResourceGrant : AggregateRoot<Guid>
{
    private ResourceGrant()
        : base(Guid.Empty)
    {
    }

    public ResourceGrant(
        Guid id,
        GrantSubjectType subjectType,
        Guid subjectId,
        ResourceType resourceType,
        string resourceId,
        GrantAction actions,
        string createdBy,
        DateTimeOffset now)
        : base(id)
    {
        if (actions == GrantAction.None)
        {
            throw new DomainException("grant.actions_required", "At least one action must be granted.");
        }

        SubjectType = subjectType;
        SubjectId = subjectId;
        ResourceType = resourceType;
        ResourceId = string.IsNullOrWhiteSpace(resourceId) ? "*" : resourceId.Trim();
        Actions = actions;
        CreatedBy = createdBy;
        CreatedAt = now;
    }

    public GrantSubjectType SubjectType { get; private set; }

    public Guid SubjectId { get; private set; }

    public ResourceType ResourceType { get; private set; }

    public string ResourceId { get; private set; } = "*";

    public GrantAction Actions { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public bool Matches(ResourceType resourceType, string resourceId) =>
        ResourceType == resourceType &&
        (ResourceId == "*" || string.Equals(ResourceId, resourceId, StringComparison.Ordinal));

    public bool Allows(GrantAction action) =>
        action != GrantAction.None &&
        ((Actions & action) == action || (Actions & GrantAction.Manage) == GrantAction.Manage);
}
