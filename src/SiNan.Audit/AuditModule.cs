using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Shared.Modules;

namespace SiNan.Audit;

/// <summary>
/// Audit module: operation audit trail and query.
/// </summary>
public static class AuditModule
{
    public static ModuleInfo Info { get; } = new("Audit", "Operation audit trail and query.", "scaffold");

    public static IServiceCollection AddAuditModule(this IServiceCollection services, IConfiguration configuration)
    {
        return services;
    }
}
