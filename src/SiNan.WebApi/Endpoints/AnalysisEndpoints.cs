using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SiNan.Application.Analysis;
using SiNan.Application.Authorization;
using SiNan.WebApi.Auditing;
using SiNan.WebApi.Authentication;

namespace SiNan.WebApi.Endpoints;

/// <summary>
/// Deterministic platform analysis. Every report is filtered by the permissions
/// of the caller, so a report never leaks a domain the caller may not see.
/// </summary>
public static class AnalysisEndpoints
{
    public static IEndpointRouteBuilder MapAnalysisEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/analysis");

        group.MapGet("/configuration", async (
                PlatformAnalysisService analysis,
                CancellationToken cancellationToken) =>
                Results.Ok(await analysis.AnalyzeConfigurationAsync(cancellationToken)))
            .WithAudit("analysis.configuration", "analysis")
            .RequirePermission(PermissionCodes.ConfigView);

        group.MapGet("/services", async (
                PlatformAnalysisService analysis,
                CancellationToken cancellationToken) =>
                Results.Ok(await analysis.AnalyzeServicesAsync(cancellationToken)))
            .WithAudit("analysis.services", "analysis")
            .RequirePermission(PermissionCodes.RegistryView);

        // The risk report mixes grants, configuration and registry findings, so
        // the caller must be allowed to see all three domains.
        group.MapGet("/risks", async (
                PlatformAnalysisService analysis,
                CancellationToken cancellationToken) =>
                Results.Ok(await analysis.AnalyzeRisksAsync(cancellationToken)))
            .WithAudit("analysis.risks", "analysis")
            .RequirePermission(PermissionCodes.GovernanceView)
            .RequirePermission(PermissionCodes.ConfigView)
            .RequirePermission(PermissionCodes.RegistryView);

        return endpoints;
    }
}
