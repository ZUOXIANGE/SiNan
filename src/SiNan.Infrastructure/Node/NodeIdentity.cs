using Microsoft.Extensions.Configuration;
using SiNan.Application.Abstractions;

namespace SiNan.Infrastructure.Node;

/// <summary>
/// Node identity used to tag integration events. It can be pinned through the
/// Node:Id configuration value; otherwise a machine and process based value is
/// used, which is sufficient to detect event echoes inside one process.
/// </summary>
public sealed class NodeIdentity(IConfiguration configuration) : INodeIdentity
{
    public string NodeId { get; } = configuration["Node:Id"] is { Length: > 0 } configured
        ? configured
        : $"{Environment.MachineName}-{Environment.ProcessId}";
}
