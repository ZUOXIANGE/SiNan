namespace SiNan.Application.Abstractions;

public sealed record IssuedToken(string AccessToken, int ExpiresInSeconds);

public interface ITokenIssuer
{
    IssuedToken Issue(Guid userId, string username, bool globalAdmin, IReadOnlyCollection<string> roles);
}
