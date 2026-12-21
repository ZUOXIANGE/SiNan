using SiNan.Application.Configuration;
using SiNan.Application.Governance;
using SiNan.Application.Registry;
using SiNan.Domain.Configuration;
using SiNan.Domain.Governance;

namespace SiNan.Application.Analysis;

public enum FindingSeverity
{
    Info = 0,
    Warning = 1,
    Critical = 2
}

public sealed record AnalysisFinding(
    string Category,
    string Code,
    FindingSeverity Severity,
    string Title,
    string Detail,
    string? ResourceType,
    string? ResourceId);

public sealed record AnalysisReport(
    string Category,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<AnalysisFinding> Findings)
{
    public int CriticalCount => Findings.Count(finding => finding.Severity == FindingSeverity.Critical);

    public int WarningCount => Findings.Count(finding => finding.Severity == FindingSeverity.Warning);
}

/// <summary>
/// Deterministic analysis of the platform state. It backs the AI assistant and
/// the MCP tools: every finding is reproducible and explainable without a model,
/// which keeps the assistant useful even when no LLM is configured.
/// </summary>
public sealed class PlatformAnalysisService(
    ConfigService configuration,
    RegistryService registry,
    GovernanceService governance,
    TimeProvider timeProvider)
{
    private const int LargeContentBytes = 64 * 1024;
    private const int ManyItemsThreshold = 200;

    public async Task<AnalysisReport> AnalyzeConfigurationAsync(CancellationToken cancellationToken = default)
    {
        var scopes = await configuration.ListScopesAsync(cancellationToken);
        var findings = new List<AnalysisFinding>();

        foreach (var scope in scopes)
        {
            var name = ConfigService.DescribeScope(scope);
            var (resourceType, resourceId) = Resource(scope);

            if (scope.LatestVersion == 0)
            {
                findings.Add(new AnalysisFinding(
                    "configuration",
                    "scope.never_published",
                    FindingSeverity.Warning,
                    "Scope has never been published",
                    $"{name} has no release, so clients read nothing from it.",
                    resourceType,
                    resourceId));
            }

            var items = await configuration.ListItemsAsync(scope.Id, cancellationToken);

            if (items.Count > ManyItemsThreshold)
            {
                findings.Add(new AnalysisFinding(
                    "configuration",
                    "scope.many_items",
                    FindingSeverity.Info,
                    "Scope holds a large number of items",
                    $"{name} has {items.Count} items; consider splitting it.",
                    resourceType,
                    resourceId));
            }

            var latest = scope.LatestVersion > 0
                ? await configuration.GetLatestReleaseAsync(scope.Id, cancellationToken)
                : null;

            if (latest is { IsSuccess: true } && (latest.Value.Content?.Length ?? 0) > LargeContentBytes)
            {
                findings.Add(new AnalysisFinding(
                    "configuration",
                    "release.large_content",
                    FindingSeverity.Info,
                    "Release content is large",
                    $"The latest release of {name} is {latest.Value.Content!.Length} bytes.",
                    resourceType,
                    resourceId));
            }

            if (scope.Protocol == ConfigProtocol.Apollo && scope.AppId is null)
            {
                findings.Add(new AnalysisFinding(
                    "configuration",
                    "scope.public_namespace",
                    FindingSeverity.Info,
                    "Public Apollo namespace",
                    $"{name} is a public namespace and affects every application that does not override it.",
                    resourceType,
                    resourceId));
            }

            var branches = await configuration.ListBranchesAsync(scope.Id, cancellationToken);

            foreach (var branch in branches.Where(branch => branch.BranchStatus == NamespaceBranchStatus.Active))
            {
                findings.Add(new AnalysisFinding(
                    "risk",
                    "branch.active_gray",
                    FindingSeverity.Warning,
                    "Gray branch is still active",
                    $"{name} keeps the gray branch '{branch.BranchName}' active; clients matching its rules read different values.",
                    resourceType,
                    resourceId));
            }
        }

        return Report("configuration", findings);
    }

    public async Task<AnalysisReport> AnalyzeServicesAsync(CancellationToken cancellationToken = default)
    {
        var services = await registry.ListServicesAsync(null, cancellationToken);
        var findings = new List<AnalysisFinding>();

        foreach (var service in services)
        {
            var instances = await registry.ListInstancesAsync(
                service.NamespaceId,
                service.GroupName,
                service.ServiceName,
                cancellationToken);

            if (!instances.IsSuccess)
            {
                continue;
            }

            var all = instances.Value;
            var name = $"{service.NamespaceId}/{service.GroupName}/{service.ServiceName}";

            if (all.Count == 0)
            {
                findings.Add(new AnalysisFinding(
                    "service",
                    "service.no_instances",
                    FindingSeverity.Warning,
                    "Service has no instances",
                    $"{name} is registered but has no instance, so discovery returns an empty list.",
                    "Service",
                    service.ServiceKey));
                continue;
            }

            var unhealthy = all.Count(instance => !instance.Healthy);
            if (unhealthy > 0)
            {
                findings.Add(new AnalysisFinding(
                    "service",
                    "service.unhealthy_instances",
                    FindingSeverity.Warning,
                    "Service has unhealthy instances",
                    $"{name} has {unhealthy} of {all.Count} instances marked unhealthy.",
                    "Service",
                    service.ServiceKey));
            }

            var disabled = all.Count(instance => !instance.Enabled);
            if (disabled == all.Count)
            {
                findings.Add(new AnalysisFinding(
                    "service",
                    "service.all_disabled",
                    FindingSeverity.Warning,
                    "Every instance is disabled",
                    $"{name} has {all.Count} instances and all of them are disabled.",
                    "Service",
                    service.ServiceKey));
            }

            if (!service.IsEphemeral && all.Any(instance => instance.Ephemeral))
            {
                findings.Add(new AnalysisFinding(
                    "risk",
                    "service.ephemeral_mismatch",
                    FindingSeverity.Warning,
                    "Persistent service carries ephemeral instances",
                    $"{name} is a persistent service but holds ephemeral instances.",
                    "Service",
                    service.ServiceKey));
            }

            if (service.ProtectionThreshold > 0)
            {
                var healthyRatio = (double)all.Count(instance => instance.Healthy) / all.Count;
                if (healthyRatio < service.ProtectionThreshold)
                {
                    findings.Add(new AnalysisFinding(
                        "service",
                        "service.protection_triggered",
                        FindingSeverity.Critical,
                        "Health protection is triggered",
                        $"{name} has a healthy ratio of {healthyRatio:P0}, below the threshold of {service.ProtectionThreshold:P0}.",
                        "Service",
                        service.ServiceKey));
                }
            }
        }

        return Report("service", findings);
    }

    public async Task<AnalysisReport> AnalyzeRisksAsync(CancellationToken cancellationToken = default)
    {
        var findings = new List<AnalysisFinding>();
        var grants = await governance.ListGrantsAsync(cancellationToken);

        foreach (var grant in grants)
        {
            if (grant.ResourceType == ResourceType.Global && grant.Actions.HasFlag(GrantAction.Manage))
            {
                findings.Add(new AnalysisFinding(
                    "risk",
                    "grant.global_manage",
                    FindingSeverity.Critical,
                    "Global manage grant",
                    $"Grant {grant.Id} gives {grant.Actions} on every resource to {grant.SubjectType} {grant.SubjectId}.",
                    grant.ResourceType.ToString(),
                    grant.ResourceId));
            }

            if (grant.ResourceType == ResourceType.Global && grant.Actions.HasFlag(GrantAction.Delete))
            {
                findings.Add(new AnalysisFinding(
                    "risk",
                    "grant.global_delete",
                    FindingSeverity.Warning,
                    "Global delete grant",
                    $"Grant {grant.Id} allows deleting any {grant.ResourceType} resource.",
                    grant.ResourceType.ToString(),
                    grant.ResourceId));
            }
        }

        var configurationReport = await AnalyzeConfigurationAsync(cancellationToken);
        var serviceReport = await AnalyzeServicesAsync(cancellationToken);

        findings.AddRange(configurationReport.Findings.Where(finding => finding.Category == "risk"));
        findings.AddRange(serviceReport.Findings.Where(finding => finding.Category == "risk"));

        return Report("risk", findings);
    }

    private AnalysisReport Report(string category, List<AnalysisFinding> findings) => new(
        category,
        timeProvider.GetUtcNow(),
        findings
            .OrderByDescending(finding => finding.Severity)
            .ThenBy(finding => finding.Code, StringComparer.Ordinal)
            .ToArray());

    private static (string Type, string Id) Resource(ConfigScopeSummary scope) => scope.Protocol == ConfigProtocol.Apollo
        ? ("App", scope.AppId ?? string.Empty)
        : ("Namespace", scope.NamespaceId ?? string.Empty);
}
