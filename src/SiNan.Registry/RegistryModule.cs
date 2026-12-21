using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Shared.Modules;

namespace SiNan.Registry;

/// <summary>
/// Registry domain module: services, clusters, instances, heartbeats, health
/// checks, subscriptions and discovery. Phase 5 implements it.
/// </summary>
public static class RegistryModule
{
    public static ModuleInfo Info { get; } = new("Registry", "Service registry and discovery domain.", "scaffold");

    public static IServiceCollection AddRegistryModule(this IServiceCollection services, IConfiguration configuration)
    {
        return services;
    }
}
