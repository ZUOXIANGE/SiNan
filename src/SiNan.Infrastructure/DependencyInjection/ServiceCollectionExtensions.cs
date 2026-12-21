using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SiNan.Application.Abstractions;
using SiNan.Infrastructure.Caching;
using SiNan.Infrastructure.HealthChecks;
using SiNan.Infrastructure.Messaging;
using SiNan.Infrastructure.Options;
using SiNan.Infrastructure.Outbox;
using SiNan.Infrastructure.Persistence;
using StackExchange.Redis;

namespace SiNan.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers PostgreSQL, Redis, the outbox and the event bus. Each dependency
    /// can be switched off through configuration so that hosts and tests run
    /// without external services.
    /// </summary>
    public static IServiceCollection AddSiNanInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<InfrastructureOptions>(configuration.GetSection(InfrastructureOptions.SectionName));
        services.AddSingleton(TimeProvider.System);

        var options = configuration.GetSection(InfrastructureOptions.SectionName).Get<InfrastructureOptions>()
                      ?? new InfrastructureOptions();

        if (options.Database.Enabled)
        {
            services.AddDbContext<SiNanDbContext>(builder =>
                builder.UseNpgsql(options.Database.ConnectionString));
            services.AddScoped<IOutboxWriter, OutboxWriter>();
        }
        else
        {
            services.AddScoped<IOutboxWriter, NullOutboxWriter>();
        }

        if (options.Redis.Enabled)
        {
            services.AddSingleton<RedisConnectionProvider>();
            services.AddSingleton<IConnectionMultiplexer>(provider =>
                provider.GetRequiredService<RedisConnectionProvider>().GetConnectionAsync().GetAwaiter().GetResult());
            services.AddSingleton<IEventBus, RedisEventBus>();
        }
        else
        {
            services.AddSingleton<IEventBus, InMemoryEventBus>();
        }

        if (options.Outbox.Enabled && options.Database.Enabled)
        {
            services.AddHostedService<OutboxDispatcherHostedService>();
        }

        return services;
    }

    /// <summary>
    /// Adds dependency health checks for the readiness probe.
    /// </summary>
    public static IHealthChecksBuilder AddSiNanInfrastructureHealthChecks(
        this IHealthChecksBuilder builder,
        IConfiguration configuration)
    {
        var options = configuration.GetSection(InfrastructureOptions.SectionName).Get<InfrastructureOptions>()
                      ?? new InfrastructureOptions();

        if (options.Database.Enabled)
        {
            builder.AddCheck<PostgresHealthCheck>("postgres", HealthStatus.Unhealthy, tags: ["ready"]);
        }

        if (options.Redis.Enabled)
        {
            builder.AddCheck<RedisHealthCheck>("redis", HealthStatus.Unhealthy, tags: ["ready"]);
        }

        return builder;
    }
}
