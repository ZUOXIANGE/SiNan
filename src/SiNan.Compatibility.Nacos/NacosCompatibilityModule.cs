using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Shared.Modules;

namespace SiNan.Compatibility.Nacos;

/// <summary>
/// Nacos protocol adapter (baseline Nacos 3.3.1). Phase 6 implements the gRPC and
/// HTTP client API surface, authentication, listeners, subscriptions and pushes.
/// </summary>
public static class NacosCompatibilityModule
{
    public static ModuleInfo Info { get; } = new("Compatibility.Nacos", "Nacos protocol adapter (3.3.1).", "scaffold");

    public static IServiceCollection AddNacosCompatibility(this IServiceCollection services, IConfiguration configuration)
    {
        return services;
    }
}
