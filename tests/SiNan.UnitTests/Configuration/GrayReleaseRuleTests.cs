using SiNan.Domain.Configuration;
using Xunit;

namespace SiNan.UnitTests.Configuration;

public class GrayReleaseRuleTests
{
    [Fact]
    public void Rule_matches_by_ip_or_label_for_the_same_application()
    {
        var rule = new GrayReleaseRuleItem("orders", ["10.0.0.1"], ["canary"]);

        Assert.True(rule.Matches("orders", "10.0.0.1", null));
        Assert.True(rule.Matches("ORDERS", null, "canary"));
        Assert.False(rule.Matches("orders", "10.0.0.2", "other"));
        Assert.False(rule.Matches("payments", "10.0.0.1", "canary"));
    }

    [Fact]
    public void Wildcards_match_any_client_value()
    {
        var rule = new GrayReleaseRuleItem("orders", ["*"], []);

        Assert.True(rule.Matches("orders", "192.168.0.5", null));
        Assert.False(rule.Matches("orders", null, null));
    }

    [Fact]
    public void Gray_rule_only_matches_while_the_branch_is_active()
    {
        var now = DateTimeOffset.UtcNow;
        var rule = new ConfigGrayRule(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "gray",
            [new GrayReleaseRuleItem("orders", [], ["canary"])],
            releaseId: null,
            "tester",
            now);

        Assert.True(rule.Matches("orders", null, "canary"));

        rule.Abandon("tester", now);

        Assert.Equal(NamespaceBranchStatus.Deleted, rule.BranchStatus);
        Assert.False(rule.Matches("orders", null, "canary"));

        rule.UpdateRules([new GrayReleaseRuleItem("orders", [], ["canary"])], null, "tester", now);

        Assert.True(rule.Matches("orders", null, "canary"));
    }
}
