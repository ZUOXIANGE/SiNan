using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Sinks.OpenTelemetry;
using SiNan.Observability.Options;

namespace SiNan.Observability;

public static class SerilogExtensions
{
    /// <summary>
    /// Adds an OTLP log sink so that application logs reach the same backend as
    /// traces and metrics (OpenObserve via the collector; see ADR-0012).
    /// The sink is only added when an OTLP endpoint is configured.
    /// </summary>
    public static LoggerConfiguration AddSiNanOpenTelemetrySink(
        this LoggerConfiguration loggerConfiguration,
        IConfiguration configuration)
    {
        var options = configuration.GetSection(ObservabilityOptions.SectionName).Get<ObservabilityOptions>()
                      ?? new ObservabilityOptions();

        if (!options.LogsEnabled || !Uri.TryCreate(options.OtlpEndpoint, UriKind.Absolute, out var endpoint))
        {
            return loggerConfiguration;
        }

        loggerConfiguration.WriteTo.OpenTelemetry(sink =>
        {
            sink.Endpoint = endpoint.ToString().TrimEnd('/');
            sink.Protocol = OtlpProtocol.HttpProtobuf;
            sink.ResourceAttributes = new Dictionary<string, object>
            {
                ["service.name"] = options.ServiceName
            };
        });

        return loggerConfiguration;
    }
}
