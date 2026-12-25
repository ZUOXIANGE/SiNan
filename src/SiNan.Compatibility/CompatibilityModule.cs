using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Shared.Modules;

namespace SiNan.Compatibility;

/// <summary>
/// Shared compatibility infrastructure. Protocol specific models must never live
/// here; see ADR-0002.
/// </summary>
public static class CompatibilityModule
{
    public static ModuleInfo Info { get; } = new("Compatibility", "Shared tenant/format conventions for protocol adapters.", "implemented");

    public static IServiceCollection AddCompatibilityInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        return services;
    }
}
