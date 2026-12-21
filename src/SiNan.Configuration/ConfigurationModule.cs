using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Application.Configuration;
using SiNan.Shared.Modules;

namespace SiNan.Configuration;

/// <summary>
/// Configuration domain module: namespaces, items, versions, releases, history,
/// rollback, change events, cache and subscriptions. Phase 3 implements it.
/// </summary>
public static class ConfigurationModule
{
    public static ModuleInfo Info { get; } = new("Configuration", "Configuration management domain.", "implemented");

    public static IServiceCollection AddConfigurationModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<ConfigService>();
        return services;
    }
}
