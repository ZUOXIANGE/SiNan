using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SiNan.Application.Abstractions;
using SiNan.Infrastructure.Options;

namespace SiNan.Infrastructure.Security;

/// <summary>
/// Validates management access tokens with the same parameters as the web host,
/// so protocol adapters can authenticate clients without referencing the host.
/// </summary>
public sealed class JwtAccessTokenValidator(IOptions<JwtOptions> options) : IAccessTokenValidator
{
    private readonly JwtOptions _options = options.Value;
    private readonly JwtSecurityTokenHandler _handler = new();

    public bool TryValidate(string? token, out AccessTokenPrincipal? principal)
    {
        principal = null;

        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(_options.SigningKey))
        {
            return false;
        }

        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = _options.Issuer,
            ValidateAudience = true,
            ValidAudience = _options.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        try
        {
            var claims = _handler.ValidateToken(token, parameters, out _);
            var userId = claims.FindFirstValue(ClaimTypes.NameIdentifier);
            var username = claims.FindFirstValue(ClaimTypes.Name);

            if (!Guid.TryParse(userId, out var id) || string.IsNullOrWhiteSpace(username))
            {
                return false;
            }

            var roles = claims.FindAll(ClaimTypes.Role).Select(claim => claim.Value).ToArray();
            var globalAdmin = string.Equals(claims.FindFirstValue("global_admin"), "true", StringComparison.OrdinalIgnoreCase);

            principal = new AccessTokenPrincipal(id, username, roles, globalAdmin);
            return true;
        }
        catch (Exception exception) when (exception is SecurityTokenException or ArgumentException)
        {
            return false;
        }
    }
}
