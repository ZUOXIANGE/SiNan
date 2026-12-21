namespace SiNan.Shared.Results;

/// <summary>
/// Error categories used to map failures onto transport specific responses
/// (HTTP status codes for the management API and the Apollo adapter, gRPC and
/// Nacos error codes for the Nacos adapter).
/// </summary>
public enum ErrorType
{
    Failure = 0,
    Validation = 1,
    NotFound = 2,
    Conflict = 3,
    Unauthorized = 4,
    Forbidden = 5,
    Unavailable = 6,
    Unexpected = 7
}

/// <summary>
/// A transport agnostic error description.
/// </summary>
/// <param name="Code">Stable, machine readable error code.</param>
/// <param name="Message">Human readable description; must not contain secrets.</param>
/// <param name="Type">Error category.</param>
public sealed record Error(string Code, string Message, ErrorType Type)
{
    public static readonly Error None = new(string.Empty, string.Empty, ErrorType.Failure);

    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);

    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);

    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorType.Unauthorized);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);

    public static Error Unavailable(string code, string message) => new(code, message, ErrorType.Unavailable);

    public static Error Failure(string code, string message) => new(code, message, ErrorType.Failure);
}
