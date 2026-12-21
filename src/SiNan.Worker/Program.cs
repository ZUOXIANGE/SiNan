using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using SiNan.Infrastructure.DependencyInjection;
using SiNan.Observability;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog(logger => logger
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .AddSiNanOpenTelemetrySink(builder.Configuration));

builder.Services.AddSiNanInfrastructure(builder.Configuration);
builder.Services.AddSiNanObservability(builder.Configuration, "SiNan.Worker");

var host = builder.Build();

await host.RunAsync();
