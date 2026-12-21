using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Shared.Modules;

namespace SiNan.Mcp;

/// <summary>
/// MCP server module. Phase 9 exposes read-only tools with resource level
/// authorization and audit; see ADR-0010.
/// </summary>
public static class McpModule
{
    public static ModuleInfo Info { get; } = new("Mcp", "MCP server with read-only tools.", "scaffold");

    public static IServiceCollection AddMcpModule(this IServiceCollection services, IConfiguration configuration)
    {
        return services;
    }
}
