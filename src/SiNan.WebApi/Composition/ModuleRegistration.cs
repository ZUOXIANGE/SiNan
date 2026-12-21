using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Audit;
using SiNan.Compatibility;
using SiNan.Compatibility.Apollo;
using SiNan.Compatibility.Nacos;
using SiNan.Configuration;
using SiNan.Governance;
using SiNan.Identity;
using SiNan.Mcp;
using SiNan.Registry;
using SiNan.Shared.Modules;

namespace SiNan.WebApi.Composition;

/// <summary>
/// Composition root for the platform modules. Modules stay independent; this is
/// the only place that knows about all of them.
/// </summary>
public static class ModuleRegistration
{
    public static IReadOnlyList<ModuleInfo> Modules { get; } =
    [
        IdentityModule.Info,
        GovernanceModule.Info,
        AuditModule.Info,
        ConfigurationModule.Info,
        RegistryModule.Info,
        CompatibilityModule.Info,
        ApolloCompatibilityModule.Info,
        NacosCompatibilityModule.Info,
        McpModule.Info
    ];

    public static IServiceCollection AddSiNanModules(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddIdentityModule(configuration);
        services.AddGovernanceModule(configuration);
        services.AddAuditModule(configuration);
        services.AddConfigurationModule(configuration);
        services.AddRegistryModule(configuration);
        services.AddCompatibilityInfrastructure(configuration);
        services.AddApolloCompatibility(configuration);
        services.AddNacosCompatibility(configuration);
        services.AddMcpModule(configuration);

        return services;
    }
}
