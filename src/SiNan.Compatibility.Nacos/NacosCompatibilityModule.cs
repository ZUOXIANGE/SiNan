using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SiNan.Application.Abstractions;
using SiNan.Shared.Modules;

namespace SiNan.Compatibility.Nacos;

/// <summary>
/// Nacos protocol adapter (baseline Nacos 3.3.1). Phase 6 implements the gRPC and
/// HTTP client API surface, authentication, listeners, subscriptions and pushes.
/// </summary>
public static class NacosCompatibilityModule
{
    public static ModuleInfo Info { get; } = new("Compatibility.Nacos", "Nacos protocol adapter (3.3.1).", "implemented");

    public static IServiceCollection AddNacosCompatibility(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<NacosOptions>(configuration.GetSection(NacosOptions.SectionName));
        services.AddSingleton<NacosConnectionRegistry>();
        services.AddSingleton<ISubscriptionSnapshotProvider>(provider =>
            provider.GetRequiredService<NacosConnectionRegistry>());
        services.AddSingleton<NacosClientAuthenticator>();
        services.AddSingleton<NacosPushDispatcher>();
        services.AddHostedService<NacosPushHostedService>();
        services.AddHostedService<NacosFullResyncHostedService>();
        return services;
    }
}
