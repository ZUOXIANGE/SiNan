using SiNan.Domain.Configuration;
using SiNan.Domain.Governance;
using Xunit;

namespace SiNan.UnitTests.Configuration;

public class ConfigScopeTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public void Apollo_scope_keeps_its_coordinates_and_watch_keys()
    {
        var scope = ConfigScope.CreateApollo(
            Guid.NewGuid(),
            "orders",
            "PRO",
            "shanghai",
            "application",
            ConfigFormat.Properties,
            Now);

        Assert.Equal(ConfigProtocol.Apollo, scope.Protocol);
        Assert.Equal("orders+shanghai+application", scope.NotificationKey);
        Assert.Equal(
            ["orders+shanghai+application", "orders+default+application"],
            scope.GetApolloWatchKeys().ToArray());
        Assert.Equal(
            ["apollo:PRO:orders+shanghai+application", "apollo:PRO:orders+default+application"],
            scope.GetNotificationKeys().ToArray());
        Assert.Equal((ResourceType.App, "orders"), scope.GetAuthorizationResource());
    }

    [Fact]
    public void Apollo_scope_on_the_default_cluster_only_watches_the_default_key()
    {
        var scope = ConfigScope.CreateApollo(
            Guid.NewGuid(),
            "orders",
            "DEV",
            cluster: " ",
            "application",
            ConfigFormat.Properties,
            Now);

        Assert.Equal(ConfigScope.DefaultCluster, scope.Cluster);
        Assert.Equal(["orders+default+application"], scope.GetApolloWatchKeys().ToArray());
    }

    [Fact]
    public void Nacos_scope_uses_the_group_key_and_namespace_authorization()
    {
        var scope = ConfigScope.CreateNacos(
            Guid.NewGuid(),
            namespaceId: " ",
            group: " ",
            "app.yaml",
            ConfigFormat.Yaml,
            Now);

        Assert.Equal(ConfigScope.PublicNamespaceId, scope.NamespaceId);
        Assert.Equal(ConfigScope.DefaultGroup, scope.Group);
        Assert.Equal("app.yaml+DEFAULT_GROUP+public", scope.NotificationKey);
        Assert.Equal(["app.yaml+DEFAULT_GROUP+public"], scope.GetApolloWatchKeys().ToArray());
        Assert.Equal(["app.yaml+DEFAULT_GROUP+public"], scope.GetNotificationKeys().ToArray());
        Assert.Equal((ResourceType.Namespace, ConfigScope.PublicNamespaceId), scope.GetAuthorizationResource());
    }

    [Fact]
    public void Versions_increase_monotonically()
    {
        var scope = ConfigScope.CreateNacos(Guid.NewGuid(), "public", "DEFAULT_GROUP", "app", ConfigFormat.Text, Now);

        Assert.Equal(1, scope.NextVersion(Now));
        Assert.Equal(2, scope.NextVersion(Now));
        Assert.Equal(2, scope.LatestVersion);
    }
}
