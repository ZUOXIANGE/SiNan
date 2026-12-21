namespace SiNan.Application.Abstractions;

/// <summary>
/// The actor of the current management request. Protocol adapters use their own
/// client identities and must not rely on this abstraction.
/// </summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    Guid? UserId { get; }

    string? Username { get; }

    IReadOnlyCollection<string> Roles { get; }

    string? TraceId { get; }

    string? Source { get; }
}
