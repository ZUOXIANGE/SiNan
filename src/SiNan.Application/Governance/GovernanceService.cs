using SiNan.Application.Abstractions;
using SiNan.Domain.Governance;
using SiNan.Shared.Results;

namespace SiNan.Application.Governance;

public sealed record GrantSummary(
    Guid Id,
    GrantSubjectType SubjectType,
    Guid SubjectId,
    ResourceType ResourceType,
    string ResourceId,
    GrantAction Actions,
    string CreatedBy,
    DateTimeOffset CreatedAt);

/// <summary>
/// Governance use cases: resource level grants for users and roles.
/// </summary>
public sealed class GovernanceService(IGrantStore grants, TimeProvider timeProvider)
{
    public async Task<Result<Guid>> CreateGrantAsync(
        GrantSubjectType subjectType,
        Guid subjectId,
        ResourceType resourceType,
        string resourceId,
        GrantAction actions,
        string createdBy,
        CancellationToken cancellationToken = default)
    {
        if (actions == GrantAction.None)
        {
            return Result<Guid>.Failure(
                Error.Validation("governance.actions_required", "At least one action must be granted."));
        }

        var grant = new ResourceGrant(
            Guid.NewGuid(),
            subjectType,
            subjectId,
            resourceType,
            resourceId,
            actions,
            createdBy,
            timeProvider.GetUtcNow());

        await grants.AddAsync(grant, cancellationToken);
        await grants.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(grant.Id);
    }

    public async Task<IReadOnlyList<GrantSummary>> ListGrantsAsync(CancellationToken cancellationToken = default)
    {
        var all = await grants.ListAsync(cancellationToken);
        return all
            .Select(grant => new GrantSummary(
                grant.Id,
                grant.SubjectType,
                grant.SubjectId,
                grant.ResourceType,
                grant.ResourceId,
                grant.Actions,
                grant.CreatedBy,
                grant.CreatedAt))
            .ToArray();
    }

    public async Task<Result> RevokeGrantAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!await grants.RemoveAsync(id, cancellationToken))
        {
            return Result.Failure(Error.NotFound("governance.grant_not_found", "The grant does not exist."));
        }

        await grants.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
