namespace SiNan.Domain.Primitives;

/// <summary>
/// Exception for violated domain invariants. Protocol adapters translate it into
/// their own error representation; it must never leak to clients unchanged.
/// </summary>
public class DomainException : Exception
{
    public DomainException(string code, string message)
        : base(message) => Code = code;

    public string Code { get; }
}
