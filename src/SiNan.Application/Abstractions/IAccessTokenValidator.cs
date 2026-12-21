namespace SiNan.Application.Abstractions;

public sealed record AccessTokenPrincipal(
    Guid UserId,
    string Username,
    IReadOnlyList<string> Roles,
    bool GlobalAdmin);

/// <summary>
/// Validates a management access token. Protocol adapters use it for client
/// authentication (for example the Nacos access token) without depending on the
/// web host.
/// </summary>
public interface IAccessTokenValidator
{
    bool TryValidate(string? token, out AccessTokenPrincipal? principal);
}
