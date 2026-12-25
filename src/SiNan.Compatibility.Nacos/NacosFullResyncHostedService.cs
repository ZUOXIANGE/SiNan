using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SiNan.Application.Abstractions;
using SiNan.Shared.Diagnostics;

namespace SiNan.Compatibility.Nacos;

/// <summary>
/// Full state resynchronisation for active Nacos listeners and subscriptions
/// (risk R6). When a node starts or its event channel reconnects, any events
/// published during the gap are replayed by pushing current state for every
/// registered listener and subscription instead of waiting for the next change.
/// </summary>
internal sealed class NacosFullResyncHostedService(
    IFullResyncSignal resyncSignal,
    NacosConnectionRegistry connections,
    NacosPushDispatcher dispatcher,
    ILogger<NacosFullResyncHostedService> logger) : BackgroundService
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        void OnRequested() => _ = ResyncAllAsync(stoppingToken);

        resyncSignal.Requested += OnRequested;
        try
        {
            // Resync once after startup so clients/signal registration races do
            // not leave a node without an initial reconciliation.
            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            await ResyncAllAsync(stoppingToken);
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Host is shutting down.
        }
        finally
        {
            resyncSignal.Requested -= OnRequested;
        }
    }

    private async Task ResyncAllAsync(CancellationToken cancellationToken)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
        {
            return;
        }

        try
        {
            var snapshot = connections.All;
            var count = 0;

            foreach (var connection in snapshot)
            {
                foreach (var listener in connection.Listeners.Values)
                {
                    await dispatcher.PushConfigAsync(connection, listener, cancellationToken);
                    count++;
                }

                foreach (var subscription in connection.Subscriptions.Values)
                {
                    await dispatcher.PushServiceAsync(connection, subscription, cancellationToken);
                    count++;
                }
            }

            if (count > 0)
            {
                SiNanMetrics.FullResyncCount.Add(1);
                logger.LogInformation("Full resync pushed current state for {Count} subscriptions.", count);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Host is shutting down.
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Full resync failed; waiting for the next signal.");
        }
        finally
        {
            _gate.Release();
        }
    }
}
