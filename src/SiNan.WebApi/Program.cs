using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using SiNan.Infrastructure.DependencyInjection;
using SiNan.Observability;
using SiNan.WebApi.Composition;
using SiNan.WebApi.Endpoints;
using SiNan.WebApi.Middleware;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, loggerConfiguration) => loggerConfiguration
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .AddSiNanOpenTelemetrySink(context.Configuration));

builder.Services.AddSiNanInfrastructure(builder.Configuration);
builder.Services.AddSiNanObservability(builder.Configuration, "SiNan.WebApi");
builder.Services.AddSiNanModules(builder.Configuration);
builder.Services.AddHealthChecks().AddSiNanInfrastructureHealthChecks(builder.Configuration);
builder.Services.AddValidatorsFromAssemblies([typeof(Program).Assembly]);
builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseSerilogRequestLogging();
app.UseMiddleware<ExceptionHandlingMiddleware>();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});

app.MapPlatformEndpoints();

app.Run();

/// <summary>
/// Entry point marker used by integration tests (WebApplicationFactory).
/// </summary>
public partial class Program;
