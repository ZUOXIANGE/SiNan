using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SiNan.Application.Abstractions;
using SiNan.Application.Audit;
using SiNan.Application.Authorization;
using SiNan.WebApi.Auditing;
using SiNan.WebApi.Authentication;

namespace SiNan.WebApi.Endpoints;

public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/audit");

        group.MapGet("/", async (
                string? operationType,
                string? resourceType,
                string? resourceId,
                Guid? actorId,
                DateTimeOffset? from,
                DateTimeOffset? to,
                int? skip,
                int? take,
                AuditService audit,
                CancellationToken cancellationToken) =>
            {
                var query = new AuditQuery(
                    operationType,
                    resourceType,
                    resourceId,
                    actorId,
                    from,
                    to,
                    skip ?? 0,
                    take ?? 100);

                var entries = await audit.QueryAsync(query, cancellationToken);

                return Results.Ok(entries.Select(entry => new
                {
                    entry.Id,
                    entry.OccurredAt,
                    entry.ActorId,
                    entry.ActorName,
                    entry.OperationType,
                    entry.ResourceType,
                    entry.ResourceId,
                    entry.BeforeJson,
                    entry.AfterJson,
                    entry.Source,
                    entry.TraceId,
                    result = entry.Result.ToString(),
                    entry.FailureReason,
                    entry.RequestMethod,
                    entry.RequestPath
                }));
            })
            .WithAudit("audit.query", "audit_entry")
            .RequirePermission(PermissionCodes.AuditView);

        return endpoints;
    }
}
