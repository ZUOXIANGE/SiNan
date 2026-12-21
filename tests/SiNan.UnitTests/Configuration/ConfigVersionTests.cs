using SiNan.Domain.Configuration;
using Xunit;

namespace SiNan.UnitTests.Configuration;

public class ConfigVersionTests
{
    [Fact]
    public void Content_versions_carry_the_md5_of_the_content()
    {
        var version = ConfigVersion.FromContent(
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            ConfigFormat.Text,
            "hello",
            tag: null,
            "first",
            "tester",
            DateTimeOffset.UtcNow);

        Assert.Equal("hello", version.Content);
        Assert.Equal("5d41402abc4b2a76b9719d911017c592", version.Md5);
    }

    [Fact]
    public void Item_versions_are_ordered_by_line_then_key()
    {
        var version = ConfigVersion.FromItems(
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            ConfigFormat.Properties,
            [
                new ConfigVersionItem("b", "2", ConfigItemType.String, string.Empty, 2),
                new ConfigVersionItem("a", "1", ConfigItemType.String, string.Empty, 1),
                new ConfigVersionItem("c", "3", ConfigItemType.String, string.Empty, 1)
            ],
            "first",
            "tester",
            DateTimeOffset.UtcNow);

        Assert.Equal(["a", "c", "b"], version.Items.Select(item => item.Key).ToArray());
        Assert.Null(version.Content);
    }

    [Fact]
    public void Restoring_items_replaces_the_snapshot()
    {
        var version = ConfigVersion.FromContent(
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            ConfigFormat.Text,
            "content",
            tag: null,
            "first",
            "tester",
            DateTimeOffset.UtcNow);

        version.RestoreItems([new ConfigVersionItem("k", "v", ConfigItemType.String, string.Empty, 1)]);

        Assert.Single(version.Items);
        Assert.Equal("k", version.Items[0].Key);
    }
}
