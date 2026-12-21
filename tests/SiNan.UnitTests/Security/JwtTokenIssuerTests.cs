using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SiNan.Infrastructure.Options;
using SiNan.Infrastructure.Security;
using Xunit;

namespace SiNan.UnitTests.Security;

public class JwtTokenIssuerTests
{
    private const string SigningKey = "unit-tests-signing-key-0123456789abcdef";

    private static JwtTokenIssuer CreateIssuer() => new(
        Options.Create(new JwtOptions
        {
            Issuer = "sinan-tests",
            Audience = "sinan-tests",
            SigningKey = SigningKey,
            TokenTtlSeconds = 3600
        }),
        TimeProvider.System);

    [Fact]
    public void Issued_token_carries_identity_roles_and_admin_flag()
    {
        var userId = Guid.NewGuid();
        var issued = CreateIssuer().Issue(userId, "alice", globalAdmin: true, ["super-admin", "auditor"]);

        Assert.Equal(3600, issued.ExpiresInSeconds);

        var token = new JwtSecurityTokenHandler().ReadJwtToken(issued.AccessToken);

        Assert.Equal("sinan-tests", token.Issuer);
        Assert.Contains(token.Audiences, audience => audience == "sinan-tests");
        Assert.Equal(userId.ToString(), token.Claims.First(claim => claim.Type == JwtRegisteredClaimNames.Sub).Value);
        Assert.Equal("alice", token.Claims.First(claim => claim.Type == ClaimTypes.Name).Value);
        Assert.Equal("true", token.Claims.First(claim => claim.Type == "global_admin").Value);
        Assert.Contains(token.Claims, claim => claim.Type == ClaimTypes.Role && claim.Value == "auditor");
    }

    [Fact]
    public void Issued_token_validates_with_the_configured_key()
    {
        var issued = CreateIssuer().Issue(Guid.NewGuid(), "alice", globalAdmin: false, ["viewer"]);

        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "sinan-tests",
            ValidateAudience = true,
            ValidAudience = "sinan-tests",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
            ValidateLifetime = true
        };

        var principal = new JwtSecurityTokenHandler().ValidateToken(issued.AccessToken, parameters, out _);

        Assert.Equal("alice", principal.Identity?.Name);
        Assert.True(principal.IsInRole("viewer"));
    }

    [Fact]
    public void Issuer_requires_a_signing_key()
    {
        var issuer = new JwtTokenIssuer(
            Options.Create(new JwtOptions { SigningKey = string.Empty }),
            TimeProvider.System);

        Assert.Throws<InvalidOperationException>(() => issuer.Issue(Guid.NewGuid(), "alice", false, []));
    }
}
