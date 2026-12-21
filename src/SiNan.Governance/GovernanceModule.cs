using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Shared.Modules;

namespace SiNan.Governance;

/// <summary>
/// Governance module: resource authorization, approvals and change control.
/// </summary>
public static class GovernanceModule
{
    public static ModuleInfo Info { get; } = new("Governance", "Resource authorization, approvals and change control.", "scaffold");

    public static IServiceCollection AddGovernanceModule(this IServiceCollection services, IConfiguration configuration)
    {
        return services;
    }
}
