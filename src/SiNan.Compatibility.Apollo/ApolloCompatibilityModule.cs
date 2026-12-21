using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Shared.Modules;

namespace SiNan.Compatibility.Apollo;

/// <summary>
/// Apollo protocol adapter (baseline Apollo v3.1.0). Phase 4 implements the meta
/// server, config service, long polling notification, release and gray release.
/// </summary>
public static class ApolloCompatibilityModule
{
    public static ModuleInfo Info { get; } = new("Compatibility.Apollo", "Apollo protocol adapter (v3.1.0).", "scaffold");

    public static IServiceCollection AddApolloCompatibility(this IServiceCollection services, IConfiguration configuration)
    {
        return services;
    }
}
