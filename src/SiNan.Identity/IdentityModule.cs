using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Application.Authorization;
using SiNan.Application.Identity;
using SiNan.Shared.Modules;

namespace SiNan.Identity;

/// <summary>
/// Identity module: users, roles, permissions, tokens and access keys.
/// Phase 2 implements the domain, endpoints and the first administrator bootstrap.
/// </summary>
public static class IdentityModule
{
    public static ModuleInfo Info { get; } = new("Identity", "Unified authentication, RBAC and access keys.", "implemented");

    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IdentityService>();
        services.AddScoped<AuthorizationEvaluator>();
        return services;
    }
}
