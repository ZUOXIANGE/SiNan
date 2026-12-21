using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SiNan.Application.Abstractions;
using SiNan.Application.Registry;
using SiNan.Domain.Registry;

namespace SiNan.Infrastructure.Registry;

/// <summary>
/// Actively health checks persistent instances with a TCP probe. The database is
/// only written when the health state actually changes, never per heartbeat.
/// </summary>
internal sealed class InstanceHealthCheckHostedService(
    IServiceScopeFactory scopeFactory,
    RegistryOptions options,
    TimeProvider timeProvider,
    ILogger<InstanceHealthCheckHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(options.HealthCheckIntervalSeconds, 1));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProbeAllAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Persistent instance health check failed.");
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

    private async Task ProbeAllAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var services = scope.ServiceProvider.GetRequiredService<IServiceStore>();
        var publisher = scope.ServiceProvider.GetRequiredService<IInstanceChangePublisher>();

        var definitions = await services.ListServicesAsync(null, cancellationToken);

        foreach (var service in definitions.Where(service => !service.IsEphemeral))
        {
            var instances = await services.ListPersistentInstancesAsync(service.Id, cancellationToken);

            foreach (var instance in instances)
            {
                var healthy = await ProbeAsync(instance.Ip, instance.Port, cancellationToken);

                if (healthy == instance.Healthy)
                {
                    continue;
                }

                instance.SetHealthy(healthy, timeProvider.GetUtcNow());
                await services.SaveChangesAsync(cancellationToken);

                await publisher.PublishAsync(
                    service.Id,
                    service.ServiceKey,
                    InstanceChangeType.HealthChanged,
                    instance.BuildInstanceId(service),
                    cancellationToken);

                logger.LogInformation(
                    "Instance {Ip}:{Port} of {Service} is now {State}.",
                    instance.Ip,
                    instance.Port,
                    service.GroupedName,
                    healthy ? "healthy" : "unhealthy");
            }
        }
    }

    private async Task<bool> ProbeAsync(string ip, int port, CancellationToken cancellationToken)
    {
        using var client = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Math.Max(options.HealthCheckTimeoutMilliseconds, 100));

        try
        {
            await client.ConnectAsync(ip, port, timeout.Token);
            return true;
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException)
        {
            return false;
        }
    }
}
