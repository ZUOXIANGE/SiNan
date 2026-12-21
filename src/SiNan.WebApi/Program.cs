using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using System.Text.Json.Serialization;
using SiNan.Infrastructure.DependencyInjection;
using SiNan.Infrastructure.Persistence;
using SiNan.Observability;
using SiNan.Compatibility.Apollo;
using SiNan.WebApi.Authentication;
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
builder.Services.AddSiNanAuthentication(builder.Configuration);
builder.Services.AddHealthChecks().AddSiNanInfrastructureHealthChecks(builder.Configuration);
builder.Services.AddValidatorsFromAssemblies([typeof(Program).Assembly]);
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Infrastructure:Database:MigrateOnStartup")
    && app.Configuration.GetValue<bool>("Infrastructure:Database:Enabled"))
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<SiNanDbContext>();
    await dbContext.Database.MigrateAsync();
}

app.UseSerilogRequestLogging();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});

app.MapPlatformEndpoints();
app.MapAuthEndpoints();
app.MapIdentityEndpoints();
app.MapGovernanceEndpoints();
app.MapAuditEndpoints();
app.MapConfigurationEndpoints();
app.MapApolloCompatibilityEndpoints();
app.MapApolloAdminEndpoints();
app.MapRegistryEndpoints();

app.Run();

/// <summary>
/// Entry point marker used by integration tests (WebApplicationFactory).
/// </summary>
public partial class Program;
