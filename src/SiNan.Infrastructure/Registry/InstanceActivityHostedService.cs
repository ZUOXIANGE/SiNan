using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SiNan.Application.Abstractions;

namespace SiNan.Infrastructure.Registry;

/// <summary>
/// Feeds the node local activity buffer from the in-process instance change
/// notifier so that the portal overview can show recent service changes without
/// querying every service.
/// </summary>
internal sealed class InstanceActivityHostedService(
    IInstanceChangeNotifier notifier,
    IRecentInstanceActivity activity,
    ILogger<InstanceActivityHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var change in notifier.SubscribeAllAsync(stoppingToken))
            {
                activity.Record(new InstanceActivityEntry(
                    change.ServiceKey,
                    change.ChangeType,
                    change.InstanceId,
                    change.OccurredAt));
            }
        }
        catch (OperationCanceledException)
        {
            // Host is shutting down.
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The instance activity feed stopped unexpectedly.");
        }
    }
}
