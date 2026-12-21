using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Shared.Modules;

namespace SiNan.Mcp;

/// <summary>
/// MCP server module. Phase 9 exposes read-only tools and controlled write tools
/// with authentication, resource level authorization, audit and an approval
/// flow for every write; see ADR-0010 and ADR-0020.
/// </summary>
public static class McpModule
{
    public static ModuleInfo Info { get; } = new("Mcp", "MCP server with read-only and approval gated write tools.", "implemented");

    public static IServiceCollection AddMcpModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<McpToolGuard>();
        services.AddScoped<SiNanReadTools>();
        services.AddScoped<SiNanWriteTools>();

        services.AddMcpServer()
            .WithHttpTransport()
            .WithTools<SiNanReadTools>()
            .WithTools<SiNanWriteTools>();

        return services;
    }
}
