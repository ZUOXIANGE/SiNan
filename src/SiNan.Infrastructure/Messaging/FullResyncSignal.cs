using SiNan.Application.Abstractions;

namespace SiNan.Infrastructure.Messaging;

/// <summary>
/// In-process signal raised whenever the Redis event subscriptions are (re)
/// established. Adapters respond by pushing current state to all active
/// listeners and subscriptions, closing the window of events missed while the
/// channel was down.
/// </summary>
internal sealed class FullResyncSignal : IFullResyncSignal
{
    public event Action? Requested;

    public void Request() => Requested?.Invoke();
}
