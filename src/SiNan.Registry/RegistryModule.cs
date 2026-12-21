using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Application.Registry;
using SiNan.Shared.Modules;

namespace SiNan.Registry;

/// <summary>
/// Registry domain module: services, clusters, instances, heartbeats, health
/// checks, subscriptions and discovery. Phase 5 implements it.
/// </summary>
public static class RegistryModule
{
    public static ModuleInfo Info { get; } = new("Registry", "Service registry and discovery domain.", "implemented");

    public static IServiceCollection AddRegistryModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<RegistryService>();
        return services;
    }
}
