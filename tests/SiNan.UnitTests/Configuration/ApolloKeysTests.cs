using SiNan.Domain.Configuration;
using Xunit;

namespace SiNan.UnitTests.Configuration;

public class ApolloKeysTests
{
    [Theory]
    [InlineData("application", "application")]
    [InlineData("application.properties", "application")]
    [InlineData("datasources.json", "datasources.json")]
    [InlineData("  FX.apollo.properties  ", "FX.apollo")]
    public void Namespace_normalisation_strips_the_properties_suffix(string input, string expected) =>
        Assert.Equal(expected, ApolloKeys.NormalizeNamespace(input));

    [Fact]
    public void Protocol_and_internal_keys_use_documented_formats()
    {
        Assert.Equal("orders+shanghai+application", ApolloKeys.Protocol("orders", "shanghai", "application"));
        Assert.Equal(
            "apollo:PRO:orders+shanghai+application",
            ApolloKeys.Internal("PRO", "orders", "shanghai", "application"));
    }
}
