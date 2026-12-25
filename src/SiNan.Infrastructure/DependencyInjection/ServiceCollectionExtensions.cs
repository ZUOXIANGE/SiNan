using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SiNan.Application.Abstractions;
using SiNan.Application.Registry;
using SiNan.Infrastructure.Caching;
using SiNan.Infrastructure.HealthChecks;
using SiNan.Infrastructure.Messaging;
using SiNan.Infrastructure.Node;
using SiNan.Infrastructure.Options;
using SiNan.Infrastructure.Outbox;
using SiNan.Infrastructure.Persistence;
using SiNan.Infrastructure.Persistence.Stores;
using SiNan.Infrastructure.Registry;
using SiNan.Infrastructure.Security;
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
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.AddSingleton(TimeProvider.System);

        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ITokenIssuer, JwtTokenIssuer>();
        services.AddSingleton<IAccessTokenValidator, JwtAccessTokenValidator>();
        services.AddSingleton<INodeIdentity, NodeIdentity>();
        services.AddSingleton<IConfigCache, InMemoryConfigCache>();
        services.AddSingleton<IConfigChangeNotifier, InMemoryConfigChangeNotifier>();
        services.AddSingleton<IInstanceChangeNotifier, InMemoryInstanceChangeNotifier>();
        services.AddSingleton<IRecentInstanceActivity, InMemoryRecentInstanceActivity>();
        services.AddSingleton<IFullResyncSignal, FullResyncSignal>();
        services.AddHostedService<InstanceActivityHostedService>();
        services.AddScoped<IInstanceChangePublisher, InstanceChangePublisher>();

        var registryOptions = configuration.GetSection(RegistryOptions.SectionName).Get<RegistryOptions>()
                               ?? new RegistryOptions();
        services.AddSingleton(registryOptions);
        services.AddHostedService<EphemeralInstanceExpiryHostedService>();

        var options = configuration.GetSection(InfrastructureOptions.SectionName).Get<InfrastructureOptions>()
                      ?? new InfrastructureOptions();

        if (options.Database.Enabled)
        {
            services.AddDbContext<SiNanDbContext>(builder =>
                builder.UseNpgsql(options.Database.ConnectionString));
            services.AddScoped<IOutboxWriter, OutboxWriter>();
            services.AddScoped<IUserStore, UserStore>();
            services.AddScoped<IRoleStore, RoleStore>();
            services.AddScoped<IAccessKeyStore, AccessKeyStore>();
            services.AddScoped<IGrantStore, GrantStore>();
            services.AddScoped<IApprovalStore, ApprovalStore>();
            services.AddScoped<IAuditStore, AuditStore>();
            services.AddScoped<IConfigStore, ConfigStore>();
            services.AddScoped<IServiceStore, ServiceStore>();
            services.AddHostedService<InstanceHealthCheckHostedService>();
        }
        else
        {
            services.AddScoped<IOutboxWriter, NullOutboxWriter>();
            services.AddScoped<IUserStore, DisabledUserStore>();
            services.AddScoped<IRoleStore, DisabledRoleStore>();
            services.AddScoped<IAccessKeyStore, DisabledAccessKeyStore>();
            services.AddScoped<IGrantStore, DisabledGrantStore>();
            services.AddScoped<IApprovalStore, DisabledApprovalStore>();
            services.AddScoped<IAuditStore, DisabledAuditStore>();
            services.AddScoped<IConfigStore, DisabledConfigStore>();
            services.AddScoped<IServiceStore, DisabledServiceStore>();
        }

        if (options.Redis.Enabled)
        {
            services.AddSingleton<RedisConnectionProvider>();
            services.AddSingleton<IConnectionMultiplexer>(provider =>
                provider.GetRequiredService<RedisConnectionProvider>().GetConnectionAsync().GetAwaiter().GetResult());
            services.AddSingleton<IEventBus, RedisEventBus>();
            services.AddSingleton<RedisEphemeralInstanceStore>();
            services.AddSingleton<InMemoryEphemeralInstanceStore>();
            services.AddSingleton<ResilientEphemeralInstanceStore>();
            services.AddSingleton<IEphemeralInstanceStore>(provider =>
                provider.GetRequiredService<ResilientEphemeralInstanceStore>());
            services.AddScoped<IEphemeralSnapshotStore, PostgresEphemeralSnapshotStore>();
            if (options.Database.Enabled)
            {
                services.AddHostedService<EphemeralInstancePersistenceHostedService>();
            }

            services.AddHostedService<ConfigurationEventSubscriberHostedService>();
            services.AddHostedService<RegistryEventSubscriberHostedService>();
        }
        else
        {
            services.AddSingleton<IEventBus, InMemoryEventBus>();
            services.AddSingleton<IEphemeralInstanceStore, InMemoryEphemeralInstanceStore>();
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
