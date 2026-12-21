using SiNan.Domain.Governance;
using SiNan.Domain.Primitives;
using Xunit;

namespace SiNan.UnitTests.Governance;

public class ResourceGrantTests
{
    private static ResourceGrant CreateGrant(GrantAction actions, string resourceId = "orders") => new(
        Guid.NewGuid(),
        GrantSubjectType.User,
        Guid.NewGuid(),
        ResourceType.Namespace,
        resourceId,
        actions,
        "tests",
        DateTimeOffset.UtcNow);

    [Fact]
    public void Edit_never_implies_publish_rollback_or_delete()
    {
        var grant = CreateGrant(GrantAction.View | GrantAction.Edit);

        Assert.True(grant.Allows(GrantAction.View));
        Assert.True(grant.Allows(GrantAction.Edit));
        Assert.False(grant.Allows(GrantAction.Publish));
        Assert.False(grant.Allows(GrantAction.Rollback));
        Assert.False(grant.Allows(GrantAction.Delete));
    }

    [Fact]
    public void Manage_covers_every_action()
    {
        var grant = CreateGrant(GrantAction.Manage);

        Assert.True(grant.Allows(GrantAction.View));
        Assert.True(grant.Allows(GrantAction.Edit));
        Assert.True(grant.Allows(GrantAction.Publish));
        Assert.True(grant.Allows(GrantAction.Rollback));
        Assert.True(grant.Allows(GrantAction.Delete));
    }

    [Fact]
    public void Wildcard_resource_matches_any_resource_of_the_same_type()
    {
        var grant = CreateGrant(GrantAction.View, "*");

        Assert.True(grant.Matches(ResourceType.Namespace, "orders"));
        Assert.False(grant.Matches(ResourceType.App, "orders"));
    }

    [Fact]
    public void A_grant_without_actions_is_rejected()
    {
        Assert.Throws<DomainException>(() => CreateGrant(GrantAction.None));
    }
}
