using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SiNan.Application.Registry;

namespace SiNan.Infrastructure.Registry;

/// <summary>
/// Periodically persists live ephemeral instances to PostgreSQL and restores
/// them after a Redis outage or restart (risk R5). The Redis store remains the
/// authoritative high frequency path; the snapshot only closes the durability gap.
/// </summary>
internal sealed class EphemeralInstancePersistenceHostedService(
    ResilientEphemeralInstanceStore store,
    RedisEphemeralInstanceStore primary,
    IServiceScopeFactory scopeFactory,
    RegistryOptions options,
    TimeProvider timeProvider,
    ILogger<EphemeralInstancePersistenceHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(options.SnapshotIntervalSeconds, 1));

        // Restore immediately on startup if Redis came back empty but a durable
        // snapshot still holds live instances.
        try
        {
            await RestoreOnStartupAsync(stoppingToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Initial ephemeral instance snapshot restore failed.");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (store.IsDegraded)
                {
                    if (!await store.TryRecoverAsync(stoppingToken))
                    {
                        await store.SnapshotAsync(stoppingToken);
                    }
                }
                else
                {
                    await store.SnapshotAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Ephemeral instance snapshot persistence failed.");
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

    private async Task RestoreOnStartupAsync(CancellationToken cancellationToken)
    {
        var (online, offline) = await store.CountAsync(cancellationToken);
        if (online + offline > 0)
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var snapshotStore = scope.ServiceProvider.GetRequiredService<IEphemeralSnapshotStore>();
        var live = await snapshotStore.LoadLiveAsync(
            timeProvider.GetUtcNow().ToUnixTimeMilliseconds(),
            cancellationToken);

        if (live.Count == 0)
        {
            return;
        }

        await primary.RestoreAsync(live, cancellationToken);
        logger.LogInformation("Restored {Count} ephemeral instances from the durable snapshot on startup.", live.Count);
    }
}
