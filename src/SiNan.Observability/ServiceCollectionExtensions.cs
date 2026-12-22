using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using SiNan.Shared.Diagnostics;
using SiNan.Observability.Options;

namespace SiNan.Observability;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers OpenTelemetry tracing and metrics with an optional OTLP exporter
    /// and an optional Prometheus scraping exporter.
    /// </summary>
    public static IServiceCollection AddSiNanObservability(
        this IServiceCollection services,
        IConfiguration configuration,
        string serviceName)
    {
        // Bound so that hosts other than the exporter setup (for example the
        // portal observability endpoint) can read the same section.
        services.Configure<ObservabilityOptions>(configuration.GetSection(ObservabilityOptions.SectionName));

        var options = configuration.GetSection(ObservabilityOptions.SectionName).Get<ObservabilityOptions>()
                      ?? new ObservabilityOptions();

        var resolvedServiceName = string.IsNullOrWhiteSpace(options.ServiceName) || options.ServiceName == "SiNan"
            ? serviceName
            : options.ServiceName;

        var builder = services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(resolvedServiceName));

        // The collector endpoint is OTLP/HTTP. The exporter defaults to gRPC and does
        // not reliably append the signal path, so both the protocol and the full
        // signal URLs are set explicitly.
        var baseUrl = options.OtlpEndpoint?.TrimEnd('/');
        var hasEndpoint = Uri.TryCreate(baseUrl, UriKind.Absolute, out _);

        if (options.TracingEnabled)
        {
            builder.WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddGrpcClientInstrumentation()
                    .AddSqlClientInstrumentation()
                    .AddEntityFrameworkCoreInstrumentation()
                    .AddNpgsql()
                    // Platform spans: publish, registry, protocol adapters, MCP tools.
                    .AddSource(SiNanActivities.SourceName);

                if (hasEndpoint)
                {
                    tracing.AddOtlpExporter(exporter =>
                    {
                        exporter.Endpoint = new Uri($"{baseUrl}/v1/traces");
                        exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
                    });
                }
            });
        }

        if (options.MetricsEnabled)
        {
            builder.WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddProcessInstrumentation()
                    .AddNpgsqlInstrumentation()
                    .AddMeter(SiNanMetrics.MeterName);

                if (hasEndpoint)
                {
                    metrics.AddOtlpExporter(exporter =>
                    {
                        exporter.Endpoint = new Uri($"{baseUrl}/v1/metrics");
                        exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
                    });
                }
            });
        }

        return services;
    }
}
