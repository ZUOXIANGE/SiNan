using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.EntityFrameworkCore;
using Serilog;
using SiNan.Infrastructure.DependencyInjection;
using SiNan.Infrastructure.Persistence;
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

// `SiNan.Worker --migrate` applies the pending migrations and exits. Deployments
// run it as a one shot job so that several API replicas never migrate at once.
if (args.Contains("--migrate", StringComparer.Ordinal))
{
    using var scope = host.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<SiNanDbContext>();
    await dbContext.Database.MigrateAsync();
    return;
}

await host.RunAsync();
