using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SiNan.Compatibility.Nacos;
using SiNan.Observability.Options;

namespace SiNan.WebApi.Endpoints;

/// <summary>
/// Platform self observability for the portal. Metrics, logs and traces are
/// exported over OTLP to OpenObserve (ADR-0012); this endpoint reports what the
/// node itself can state cheaply and links to OpenObserve for the rest.
/// </summary>
public static class ObservabilityEndpoints
{
    public static IEndpointRouteBuilder MapObservabilityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/observability");

        group.MapGet("/summary", async (
                IHostEnvironment environment,
                HealthCheckService health,
                NacosConnectionRegistry nacosConnections,
                IOptions<ObservabilityOptions> observability,
                CancellationToken cancellationToken) =>
            {
                using var process = Process.GetCurrentProcess();
                var startedAt = process.StartTime.ToUniversalTime();
                var report = await health.CheckHealthAsync(cancellationToken);
                var connections = nacosConnections.All;

                return Results.Ok(new
                {
                    node = new
                    {
                        machineName = Environment.MachineName,
                        processId = Environment.ProcessId,
                        environment = environment.EnvironmentName,
                        startedAt,
                        uptimeSeconds = (long)(DateTime.UtcNow - startedAt).TotalSeconds
                    },
                    runtime = new
                    {
                        workingSetBytes = process.WorkingSet64,
                        gcHeapBytes = GC.GetTotalMemory(forceFullCollection: false),
                        gen0Collections = GC.CollectionCount(0),
                        gen1Collections = GC.CollectionCount(1),
                        gen2Collections = GC.CollectionCount(2),
                        threadPoolThreads = ThreadPool.ThreadCount
                    },
                    health = new
                    {
                        status = report.Status.ToString(),
                        checks = report.Entries.Select(entry => new
                        {
                            name = entry.Key,
                            status = entry.Value.Status.ToString(),
                            description = entry.Value.Description
                        })
                    },
                    nacos = new
                    {
                        connections = connections.Count,
                        activeStreams = connections.Count(connection => connection.Writer is not null),
                        configListeners = connections.Sum(connection => connection.Listeners.Count),
                        serviceSubscriptions = connections.Sum(connection => connection.Subscriptions.Count),
                        ephemeralInstances = connections.Sum(connection => connection.RegisteredInstances.Count)
                    },
                    openObserve = new
                    {
                        url = observability.Value.OpenObserveUrl,
                        organization = observability.Value.OpenObserveOrganization,
                        otlpEndpoint = observability.Value.OtlpEndpoint
                    }
                });
            })
            .RequireAuthorization();

        return endpoints;
    }
}
