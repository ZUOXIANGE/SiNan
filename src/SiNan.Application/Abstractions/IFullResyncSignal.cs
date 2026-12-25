namespace SiNan.Application.Abstractions;

/// <summary>
/// Signals that a node (re)joined the shared event channels and that active
/// client subscriptions must be reconciled against current state (risk R6).
/// </summary>
public interface IFullResyncSignal
{
    void Request();

    event Action Requested;
}
