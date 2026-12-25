using System.Threading;
using Microsoft.Extensions.Options;

namespace SiNan.Compatibility.Apollo;

/// <summary>
/// Caps the number of concurrent long polling requests held open per node so
/// that a burst of clients cannot exhaust worker resources (risk R11).
/// </summary>
public sealed class ApolloLongPollingLimiter(IOptions<ApolloOptions> options)
{
    private readonly SemaphoreSlim _semaphore = new(Math.Max(options.Value.MaxLongPollingRequests, 1));

    public int MaxConcurrent => Math.Max(options.Value.MaxLongPollingRequests, 1);

    public bool TryAcquire() => _semaphore.Wait(0);

    public void Release() => _semaphore.Release();
}
