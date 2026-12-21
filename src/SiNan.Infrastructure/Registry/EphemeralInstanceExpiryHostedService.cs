using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SiNan.Application.Abstractions;
using SiNan.Application.Registry;
using SiNan.Domain.Registry;

namespace SiNan.Infrastructure.Registry;

/// <summary>
/// Removes ephemeral instances whose TTL elapsed and publishes an expiry change so
/// that subscribers converge on the same instance list.
/// </summary>
internal sealed class EphemeralInstanceExpiryHostedService(
    IServiceScopeFactory scopeFactory,
    RegistryOptions options,
    TimeProvider timeProvider,
    ILogger<EphemeralInstanceExpiryHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(options.ExpiryScanIntervalSeconds, 1));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var store = scope.ServiceProvider.GetRequiredService<IEphemeralInstanceStore>();
                var publisher = scope.ServiceProvider.GetRequiredService<IInstanceChangePublisher>();

                var expired = await store.ListExpiredAsync(
                    timeProvider.GetUtcNow(),
                    Math.Max(options.ExpiryScanBatchSize, 1),
                    stoppingToken);

                foreach (var item in expired)
                {
                    await store.RemoveAsync(item.ServiceKey, item.InstanceId, stoppingToken);
                    await publisher.PublishAsync(
                        item.ServiceId,
                        item.ServiceKey,
                        InstanceChangeType.Expired,
                        item.InstanceId,
                        stoppingToken);
                }

                if (expired.Count > 0)
                {
                    logger.LogInformation("Removed {Count} expired ephemeral instances.", expired.Count);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Ephemeral instance expiry scan failed.");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
