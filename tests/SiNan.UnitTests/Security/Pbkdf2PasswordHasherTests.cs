using SiNan.Infrastructure.Security;
using Xunit;

namespace SiNan.UnitTests.Security;

public class Pbkdf2PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new();

    [Fact]
    public void Hash_uses_a_versioned_format_and_unique_salts()
    {
        var first = _hasher.Hash("correct horse battery staple");
        var second = _hasher.Hash("correct horse battery staple");

        Assert.StartsWith("pbkdf2-sha256$210000$", first, StringComparison.Ordinal);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Verify_accepts_the_original_password_and_rejects_others()
    {
        var hash = _hasher.Hash("s3cret");

        Assert.True(_hasher.Verify("s3cret", hash));
        Assert.False(_hasher.Verify("s3cret ", hash));
        Assert.False(_hasher.Verify("other", hash));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-hash")]
    [InlineData("pbkdf2-sha256$abc$AAAA$BBBB")]
    [InlineData("pbkdf2-sha256$210000$not-base64$BBBB")]
    public void Verify_rejects_malformed_hashes(string hash) => Assert.False(_hasher.Verify("s3cret", hash));
}
