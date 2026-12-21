using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SiNan.Application.Abstractions;
using SiNan.Infrastructure.Options;

namespace SiNan.Infrastructure.Security;

/// <summary>
/// Issues signed access tokens for management authentication. Roles travel in
/// the token; permissions and resource grants are evaluated server side so that
/// revocation takes effect immediately.
/// </summary>
public sealed class JwtTokenIssuer(IOptions<JwtOptions> options, TimeProvider timeProvider) : ITokenIssuer
{
    private readonly JwtOptions _options = options.Value;

    public IssuedToken Issue(Guid userId, string username, bool globalAdmin, IReadOnlyCollection<string> roles)
    {
        if (string.IsNullOrWhiteSpace(_options.SigningKey))
        {
            throw new InvalidOperationException("Jwt:SigningKey must be configured.");
        }

        var now = timeProvider.GetUtcNow();
        var expires = now.AddSeconds(_options.TokenTtlSeconds);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, username),
            new("global_admin", globalAdmin ? "true" : "false")
        };

        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: credentials);

        return new IssuedToken(new JwtSecurityTokenHandler().WriteToken(token), _options.TokenTtlSeconds);
    }
}
