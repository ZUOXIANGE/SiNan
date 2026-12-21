namespace SiNan.Application.Abstractions;

/// <summary>
/// Raised when an optimistic concurrency check fails. The application layer maps
/// it to a conflict result instead of leaking storage specific exceptions.
/// </summary>
public sealed class ConcurrencyConflictException(string message, Exception? innerException = null)
    : Exception(message, innerException);
