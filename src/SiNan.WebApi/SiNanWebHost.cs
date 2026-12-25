using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scalar.AspNetCore;
using Serilog;
using SiNan.Compatibility.Apollo;
using SiNan.Compatibility.Nacos;
using SiNan.Infrastructure.DependencyInjection;
using SiNan.Infrastructure.Persistence;
using SiNan.Observability;
using SiNan.WebApi.Assistant;
using SiNan.WebApi.Authentication;
using SiNan.WebApi.Composition;
using SiNan.WebApi.Endpoints;
using SiNan.WebApi.Middleware;
using SiNan.WebApi.RateLimiting;

namespace SiNan.WebApi;

/// <summary>
/// Composition of the SiNan web host. The production entry point and the
/// integration tests that need real sockets (for example the Nacos gRPC tests)
/// both build the host through this method.
/// </summary>
public static class SiNanWebHost
{
    public static WebApplication Build(
        string[] args,
        Action<IConfigurationBuilder>? configureConfiguration = null,
        Action<WebApplicationBuilder>? configureBuilder = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configureConfiguration?.Invoke(builder.Configuration);
        configureBuilder?.Invoke(builder);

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
        builder.Services.AddSiNanRateLimiting(builder.Configuration);
        builder.Services.AddHealthChecks().AddSiNanInfrastructureHealthChecks(builder.Configuration);
        builder.Services.AddValidatorsFromAssemblies([typeof(SiNanWebHost).Assembly]);
        builder.Services.Configure<AssistantOptions>(builder.Configuration.GetSection(AssistantOptions.SectionName));
        builder.Services.AddHttpClient("assistant");
        builder.Services.AddProblemDetails();
        builder.Services.AddOpenApi();
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.AddGrpc();

        var app = builder.Build();

        if (app.Configuration.GetValue<bool>("Infrastructure:Database:MigrateOnStartup")
            && app.Configuration.GetValue<bool>("Infrastructure:Database:Enabled"))
        {
            using var scope = app.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<SiNanDbContext>();
            dbContext.Database.Migrate();
        }

        app.UseSerilogRequestLogging();
        app.UseMiddleware<ExceptionHandlingMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();

        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });

        // API documentation: the OpenAPI document is served at /openapi/v1.json,
        // with an interactive Scalar reference at /api-reference.
        app.MapOpenApi();
        app.MapScalarApiReference("/api-reference", options => options
            .WithTitle("SiNan API")
            .WithOpenApiRoutePattern("/openapi/v1.json"));
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("ready")
        });

        app.MapPlatformEndpoints();
        app.MapAuthEndpoints();
        app.MapPermissionCatalogEndpoints();
        app.MapOverviewEndpoints();
        app.MapObservabilityEndpoints();
        app.MapIdentityEndpoints();
        app.MapGovernanceEndpoints();
        app.MapApprovalEndpoints();
        app.MapAnalysisEndpoints();
        app.MapAssistantEndpoints();
        app.MapAuditEndpoints();
        app.MapConfigurationEndpoints();
        app.MapRegistryEndpoints();
        app.MapSubscriptionEndpoints();
        app.MapApolloCompatibilityEndpoints();
        app.MapApolloAdminEndpoints();

        var nacosOptions = app.Configuration.GetSection(NacosOptions.SectionName).Get<NacosOptions>() ?? new NacosOptions();
        app.MapNacosHttpEndpoints(nacosOptions);
        app.MapGrpcService<NacosRequestService>();
        app.MapGrpcService<NacosBiStreamService>();

        // The MCP endpoint is a management surface: it requires the same bearer
        // token as the REST API and every tool call is authorized and audited.
        app.MapMcp("/mcp").RequireAuthorization();

        return app;
    }
}
