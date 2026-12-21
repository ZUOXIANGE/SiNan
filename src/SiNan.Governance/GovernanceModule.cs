using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Application.Analysis;
using SiNan.Application.Governance;
using SiNan.Shared.Modules;

namespace SiNan.Governance;

/// <summary>
/// Governance module: resource authorization, approvals and change control.
/// </summary>
public static class GovernanceModule
{
    public static ModuleInfo Info { get; } = new("Governance", "Resource authorization, approvals and change control.", "implemented");

    public static IServiceCollection AddGovernanceModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<GovernanceService>();
        services.AddScoped<ApprovalService>();
        services.AddScoped<ApprovalExecutor>();
        services.AddScoped<PlatformAnalysisService>();
        return services;
    }
}
