using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Http;
using SiNan.Application.Abstractions;

namespace SiNan.Compatibility.Nacos;

/// <summary>
/// Authenticates Nacos clients from the request headers carried in the payload
/// metadata (gRPC) or in the HTTP request (query, header). Nacos 3.3 enables
/// authentication by default, so unauthenticated requests are rejected.
/// </summary>
public sealed class NacosClientAuthenticator(IAccessTokenValidator validator, IOptions<NacosOptions> options)
{
    public const string UnauthorizedMessage = "Code: 401, Message: User not found! Please check user exist or password is right!.";

    public bool TryAuthenticate(IReadOnlyDictionary<string, string> headers, out AccessTokenPrincipal? principal)
    {
        principal = null;

        if (!options.Value.AuthEnabled)
        {
            return true;
        }

        string? token = null;

        if (headers.TryGetValue("accessToken", out var accessToken))
        {
            token = accessToken;
        }
        else if (headers.TryGetValue("authorization", out var authorization))
        {
            token = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? authorization["Bearer ".Length..]
                : authorization;
        }

        return validator.TryValidate(token, out principal);
    }

    public bool TryAuthenticate(HttpRequest request, out AccessTokenPrincipal? principal)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var queryToken = request.Query["accessToken"].FirstOrDefault();
        if (!string.IsNullOrEmpty(queryToken))
        {
            headers["accessToken"] = queryToken;
        }

        var headerToken = request.Headers["accessToken"].FirstOrDefault();
        if (!string.IsNullOrEmpty(headerToken))
        {
            headers["accessToken"] = headerToken;
        }

        var authorization = request.Headers.Authorization.FirstOrDefault();
        if (!string.IsNullOrEmpty(authorization))
        {
            headers["authorization"] = authorization;
        }

        return TryAuthenticate(headers, out principal);
    }
}
