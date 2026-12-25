using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ModelContextProtocol.Server;
using SiNan.Application.Abstractions;
using SiNan.Application.Analysis;
using SiNan.Application.Authorization;
using SiNan.Application.Configuration;
using SiNan.Application.Registry;
using SiNan.Domain.Configuration;
using SiNan.Domain.Governance;

namespace SiNan.Mcp;

/// <summary>
/// Read-only MCP tools (ADR-0010). Every tool goes through <see cref="McpToolGuard"/>,
/// so a call is authenticated, authorized against the resource and audited before
/// the body runs. Tools only use application services; they never touch the database.
/// </summary>
[McpServerToolType]
public sealed class SiNanReadTools(
    McpToolGuard guard,
    ConfigService configuration,
    RegistryService registry,
    PlatformAnalysisService analysis,
    IRecentInstanceActivity activity,
    ISubscriptionSnapshotProvider subscriptions,
    HealthCheckService health)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [McpServerTool]
    [Description("Lists the Apollo applications known to SiNan together with their namespaces.")]
    public Task<McpToolResponse> get_application(CancellationToken cancellationToken = default) =>
        guard.RunAsync(
            "get_application",
            PermissionCodes.ConfigView,
            ResourceType.App,
            null,
            GrantAction.View,
            async () =>
            {
                var scopes = await configuration.ListScopesAsync(cancellationToken);
                return scopes
                    .Where(scope => scope.Protocol == ConfigProtocol.Apollo && scope.AppId is not null)
                    .GroupBy(scope => scope.AppId!, StringComparer.Ordinal)
                    .Select(group => new
                    {
                        appId = group.Key,
                        namespaces = group.Select(scope => new
                        {
                            environment = scope.Environment,
                            cluster = scope.Cluster,
                            namespaceName = scope.NamespaceName,
                            scopeId = scope.Id,
                            latestVersion = scope.LatestVersion
                        })
                    })
                    .ToArray();
            },
            cancellationToken);

    [McpServerTool]
    [Description("Lists configuration scopes. The protocol filter accepts Apollo or Nacos.")]
    public Task<McpToolResponse> list_namespaces(
        [Description("Optional protocol filter: Apollo or Nacos.")] string? protocol = null,
        CancellationToken cancellationToken = default) =>
        guard.RunAsync(
            "list_namespaces",
            PermissionCodes.ConfigView,
            null,
            null,
            GrantAction.View,
            async () =>
            {
                var scopes = await configuration.ListScopesAsync(cancellationToken);

                if (Enum.TryParse<ConfigProtocol>(protocol, ignoreCase: true, out var parsed))
                {
                    scopes = scopes.Where(scope => scope.Protocol == parsed).ToArray();
                }

                return scopes.Select(scope => new
                {
                    scopeId = scope.Id,
                    protocol = scope.Protocol.ToString(),
                    coordinates = ConfigService.DescribeScope(scope),
                    format = scope.Format.ToString(),
                    latestVersion = scope.LatestVersion
                }).ToArray();
            },
            cancellationToken);

    [McpServerTool]
    [Description("Reads a configuration scope: its items and the content of its latest release.")]
    public Task<McpToolResponse> get_config(
        [Description("The scope identifier.")] Guid scopeId,
        CancellationToken cancellationToken = default) =>
        guard.RunAsync(
            "get_config",
            PermissionCodes.ConfigView,
            ResourceType.Namespace,
            scopeId.ToString(),
            GrantAction.View,
            async () =>
            {
                var scope = await configuration.GetScopeAsync(scopeId, cancellationToken);
                if (!scope.IsSuccess)
                {
                    throw new InvalidOperationException(scope.Error.Message);
                }

                var items = await configuration.ListItemsAsync(scopeId, cancellationToken);
                var latest = scope.Value.LatestVersion > 0
                    ? await configuration.GetLatestReleaseAsync(scopeId, cancellationToken)
                    : null;

                return new
                {
                    scope = new
                    {
                        scope.Value.Id,
                        protocol = scope.Value.Protocol.ToString(),
                        coordinates = ConfigService.DescribeScope(scope.Value),
                        scope.Value.LatestVersion
                    },
                    items = items.Select(item => new { item.Key, item.Value, type = item.Type.ToString(), item.Comment }),
                    latestRelease = latest is { IsSuccess: true }
                        ? new
                        {
                            latest.Value.Version,
                            latest.Value.Name,
                            latest.Value.Md5,
                            latest.Value.Content,
                            latest.Value.PublishedBy,
                            latest.Value.PublishedAt
                        }
                        : null
                };
            },
            cancellationToken);

    [McpServerTool]
    [Description("Reads the release history of a configuration scope.")]
    public Task<McpToolResponse> get_config_history(
        [Description("The scope identifier.")] Guid scopeId,
        CancellationToken cancellationToken = default) =>
        guard.RunAsync(
            "get_config_history",
            PermissionCodes.ConfigView,
            ResourceType.Namespace,
            scopeId.ToString(),
            GrantAction.View,
            async () =>
            {
                var history = await configuration.ListHistoryAsync(scopeId, cancellationToken);
                return history.Select(entry => new
                {
                    entry.Id,
                    operation = entry.Operation.ToString(),
                    entry.Operator,
                    entry.OccurredAt,
                    entry.OperationContext
                }).ToArray();
            },
            cancellationToken);

    [McpServerTool]
    [Description("Compares the content of two releases of a configuration scope and returns a line diff.")]
    public Task<McpToolResponse> compare_config(
        [Description("The scope identifier.")] Guid scopeId,
        [Description("The version on the left side of the comparison.")] long leftVersion,
        [Description("The version on the right side of the comparison.")] long rightVersion,
        CancellationToken cancellationToken = default) =>
        guard.RunAsync(
            "compare_config",
            PermissionCodes.ConfigView,
            ResourceType.Namespace,
            scopeId.ToString(),
            GrantAction.View,
            async () =>
            {
                var releases = await configuration.ListReleasesAsync(scopeId, cancellationToken);
                var left = releases.FirstOrDefault(release => release.Version == leftVersion);
                var right = releases.FirstOrDefault(release => release.Version == rightVersion);

                if (left is null || right is null)
                {
                    throw new InvalidOperationException("One of the requested versions does not exist.");
                }

                return new
                {
                    leftVersion,
                    rightVersion,
                    diff = DiffLines(left.Content ?? string.Empty, right.Content ?? string.Empty)
                };
            },
            cancellationToken);

    [McpServerTool]
    [Description("Lists the registered services, optionally filtered by namespace.")]
    public Task<McpToolResponse> list_services(
        [Description("Optional namespace filter.")] string? namespaceId = null,
        CancellationToken cancellationToken = default) =>
        guard.RunAsync(
            "list_services",
            PermissionCodes.RegistryView,
            ResourceType.Namespace,
            namespaceId,
            GrantAction.View,
            async () =>
            {
                var services = await registry.ListServicesAsync(namespaceId, cancellationToken);
                return services.Select(service => new
                {
                    service.Id,
                    service.NamespaceId,
                    service.GroupName,
                    service.ServiceName,
                    service.IsEphemeral,
                    service.ProtectionThreshold
                }).ToArray();
            },
            cancellationToken);

    [McpServerTool]
    [Description("Reads a service and the instances discovery would return.")]
    public Task<McpToolResponse> get_service(
        [Description("The service identifier.")] Guid serviceId,
        [Description("Only return healthy instances.")] bool healthyOnly = false,
        CancellationToken cancellationToken = default) =>
        guard.RunAsync(
            "get_service",
            PermissionCodes.RegistryView,
            ResourceType.Service,
            serviceId.ToString(),
            GrantAction.View,
            async () =>
            {
                var service = await registry.GetServiceAsync(serviceId, cancellationToken);
                if (!service.IsSuccess)
                {
                    throw new InvalidOperationException(service.Error.Message);
                }

                var info = await registry.GetServiceInfoAsync(
                    service.Value.NamespaceId,
                    service.Value.GroupName,
                    service.Value.ServiceName,
                    null,
                    healthyOnly,
                    cancellationToken);

                return new
                {
                    service = new
                    {
                        service.Value.Id,
                        service.Value.NamespaceId,
                        service.Value.GroupName,
                        service.Value.ServiceName,
                        service.Value.IsEphemeral,
                        service.Value.ProtectionThreshold
                    },
                    discovery = info.IsSuccess
                        ? new { info.Value.Instances, info.Value.ProtectionTriggered }
                        : null
                };
            },
            cancellationToken);

    [McpServerTool]
    [Description("Lists every instance of a service, including disabled and unhealthy ones.")]
    public Task<McpToolResponse> list_instances(
        [Description("The service identifier.")] Guid serviceId,
        CancellationToken cancellationToken = default) =>
        guard.RunAsync(
            "list_instances",
            PermissionCodes.RegistryView,
            ResourceType.Service,
            serviceId.ToString(),
            GrantAction.View,
            async () =>
            {
                var service = await registry.GetServiceAsync(serviceId, cancellationToken);
                if (!service.IsSuccess)
                {
                    throw new InvalidOperationException(service.Error.Message);
                }

                var instances = await registry.ListInstancesAsync(
                    service.Value.NamespaceId,
                    service.Value.GroupName,
                    service.Value.ServiceName,
                    cancellationToken);

                return instances.IsSuccess ? instances.Value : Array.Empty<InstanceSummary>();
            },
            cancellationToken);

    [McpServerTool]
    [Description("Summarises the health of a service: instance counts, healthy ratio and protection state.")]
    public Task<McpToolResponse> get_instance_health(
        [Description("The service identifier.")] Guid serviceId,
        CancellationToken cancellationToken = default) =>
        guard.RunAsync(
            "get_instance_health",
            PermissionCodes.RegistryView,
            ResourceType.Service,
            serviceId.ToString(),
            GrantAction.View,
            async () =>
            {
                var service = await registry.GetServiceAsync(serviceId, cancellationToken);
                if (!service.IsSuccess)
                {
                    throw new InvalidOperationException(service.Error.Message);
                }

                var instances = await registry.ListInstancesAsync(
                    service.Value.NamespaceId,
                    service.Value.GroupName,
                    service.Value.ServiceName,
                    cancellationToken);

                if (!instances.IsSuccess)
                {
                    throw new InvalidOperationException(instances.Error.Message);
                }

                var all = instances.Value;
                var healthy = all.Count(instance => instance.Healthy);

                return new
                {
                    serviceKey = service.Value.ServiceKey,
                    total = all.Count,
                    healthy,
                    unhealthy = all.Count - healthy,
                    disabled = all.Count(instance => !instance.Enabled),
                    healthyRatio = all.Count == 0 ? 0d : (double)healthy / all.Count,
                    protectionThreshold = service.Value.ProtectionThreshold
                };
            },
            cancellationToken);

    [McpServerTool]
    [Description("Returns the connection-bound subscriptions of a service from the local node snapshot.")]
    public Task<McpToolResponse> get_service_subscriptions(
        [Description("The service identifier.")] Guid serviceId,
        CancellationToken cancellationToken = default) =>
        guard.RunAsync(
            "get_service_subscriptions",
            PermissionCodes.RegistryView,
            ResourceType.Service,
            serviceId.ToString(),
            GrantAction.View,
            async () =>
            {
                var service = await registry.GetServiceAsync(serviceId, cancellationToken);
                if (!service.IsSuccess)
                {
                    return new McpToolResponse(false, service.Error.Message, null);
                }

                var key = $"{service.Value.NamespaceId}@@{service.Value.GroupName}@@{service.Value.ServiceName}";
                var snapshot = subscriptions.GetSnapshot();
                var matches = snapshot.Items
                    .Where(item => item.ServiceSubscriptions.Contains(key, StringComparer.Ordinal))
                    .Select(item => new
                    {
                        item.ConnectionId,
                        item.UserId,
                        item.HasPushStream,
                        subscriptions = item.ServiceSubscriptions
                            .Where(entry => entry == key)
                            .ToArray(),
                        configListeners = item.ConfigListeners.Count,
                        registeredInstances = item.RegisteredInstances
                    })
                    .ToArray();

                return new McpToolResponse(true, null, new
                {
                    serviceKey = key,
                    totalConnections = snapshot.Connections,
                    subscriberCount = matches.Length,
                    subscribers = matches
                });
            },
            cancellationToken);

    [McpServerTool]
    [Description("Returns the most recent configuration releases and instance changes.")]
    public Task<McpToolResponse> get_recent_changes(
        [Description("How many entries to return per category.")] int limit = 10,
        CancellationToken cancellationToken = default) =>
        guard.RunAsync(
            "get_recent_changes",
            PermissionCodes.ConfigView,
            null,
            null,
            GrantAction.View,
            async () => new
            {
                configuration = await configuration.ListRecentChangesAsync(limit, cancellationToken),
                services = activity.GetRecent(limit)
            },
            cancellationToken);

    [McpServerTool]
    [Description("Returns the platform health checks and the deterministic risk analysis.")]
    public Task<McpToolResponse> get_platform_health(CancellationToken cancellationToken = default) =>
        guard.RunAsync(
            "get_platform_health",
            PermissionCodes.ConfigView,
            null,
            null,
            GrantAction.View,
            async () =>
            {
                var report = await health.CheckHealthAsync(cancellationToken);
                var risks = await analysis.AnalyzeRisksAsync(cancellationToken);

                return new
                {
                    status = report.Status.ToString(),
                    checks = report.Entries.Select(entry => new
                    {
                        name = entry.Key,
                        status = entry.Value.Status.ToString(),
                        description = entry.Value.Description
                    }),
                    risks = new
                    {
                        risks.CriticalCount,
                        risks.WarningCount,
                        findings = risks.Findings
                    }
                };
            },
            cancellationToken);

    private static object[] DiffLines(string left, string right)
    {
        var a = left.Split('\n');
        var b = right.Split('\n');
        var lengths = new int[a.Length + 1, b.Length + 1];

        for (var i = a.Length - 1; i >= 0; i--)
        {
            for (var j = b.Length - 1; j >= 0; j--)
            {
                lengths[i, j] = a[i] == b[j]
                    ? lengths[i + 1, j + 1] + 1
                    : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        var result = new List<object>();
        int x = 0, y = 0;

        while (x < a.Length && y < b.Length)
        {
            if (a[x] == b[y])
            {
                result.Add(new { type = "same", text = a[x] });
                x++;
                y++;
            }
            else if (lengths[x + 1, y] >= lengths[x, y + 1])
            {
                result.Add(new { type = "removed", text = a[x] });
                x++;
            }
            else
            {
                result.Add(new { type = "added", text = b[y] });
                y++;
            }
        }

        while (x < a.Length)
        {
            result.Add(new { type = "removed", text = a[x] });
            x++;
        }

        while (y < b.Length)
        {
            result.Add(new { type = "added", text = b[y] });
            y++;
        }

        return result.ToArray();
    }
}
