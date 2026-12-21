using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SiNan.Application.Abstractions;
using SiNan.Infrastructure.Options;
using SiNan.Infrastructure.Persistence;
using SiNan.Infrastructure.Persistence.Entities;

namespace SiNan.Infrastructure.Outbox;

/// <summary>
/// Dispatches pending outbox rows to the event bus. Configuration and registry
/// events keep their own channels; the dispatcher only guarantees at-least-once
/// delivery with bounded retries.
/// </summary>
internal sealed class OutboxDispatcherHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<InfrastructureOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboxDispatcherHostedService> logger) : BackgroundService
{
    private readonly OutboxOptions _outbox = options.Value.Outbox;
    private readonly bool _databaseEnabled = options.Value.Database.Enabled;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_outbox.Enabled || !_databaseEnabled)
        {
            logger.LogInformation("Outbox dispatcher is disabled.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var dispatched = await DispatchBatchAsync(stoppingToken);
                if (dispatched == 0)
                {
                    await Task.Delay(_outbox.PollInterval, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Outbox dispatch cycle failed.");
                await Task.Delay(_outbox.PollInterval, stoppingToken);
            }
        }
    }

    private async Task<int> DispatchBatchAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SiNanDbContext>();
        var eventBus = scope.ServiceProvider.GetRequiredService<IEventBus>();
        var now = timeProvider.GetUtcNow();

        var pending = await dbContext.OutboxMessages
            .Where(message => message.Status == OutboxStatus.Pending
                              && (message.NextAttemptAt == null || message.NextAttemptAt <= now))
            .OrderBy(message => message.Id)
            .Take(_outbox.BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var message in pending)
        {
            try
            {
                await eventBus.PublishAsync(message.ToIntegrationEvent(), cancellationToken);
                message.MarkProcessed(timeProvider.GetUtcNow());
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "Failed to dispatch outbox message {EventId} (attempt {Attempts}).",
                    message.EventId,
                    message.Attempts + 1);

                message.MarkFailedAttempt(
                    exception.Message,
                    timeProvider.GetUtcNow(),
                    _outbox.MaxAttempts,
                    _outbox.PollInterval);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return pending.Count;
    }
}
