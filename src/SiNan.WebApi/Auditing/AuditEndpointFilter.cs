using Microsoft.AspNetCore.Http;
using SiNan.Application.Abstractions;
using SiNan.Domain.Audit;

namespace SiNan.WebApi.Auditing;

/// <summary>
/// Describes the audit record an endpoint produces.
/// </summary>
internal sealed record AuditDescriptor(string OperationType, string ResourceType);

/// <summary>
/// Writes an audit entry for every management operation. Handlers may enrich the
/// entry by setting <c>audit.before</c>, <c>audit.after</c> and
/// <c>audit.resourceId</c> on <see cref="HttpContext.Items"/>.
/// </summary>
internal sealed class AuditEndpointFilter : IEndpointFilter
{
    public const string BeforeItemKey = "audit.before";
    public const string AfterItemKey = "audit.after";
    public const string ResourceIdItemKey = "audit.resourceId";

    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        var descriptor = httpContext.GetEndpoint()?.Metadata.GetMetadata<AuditDescriptor>();
        var result = await next(context);

        if (descriptor is null)
        {
            return result;
        }

        try
        {
            var services = httpContext.RequestServices;
            var auditStore = services.GetRequiredService<IAuditStore>();
            var currentUser = services.GetRequiredService<ICurrentUser>();
            var timeProvider = services.GetRequiredService<TimeProvider>();

            var statusCode = result is IStatusCodeHttpResult statusResult
                ? statusResult.StatusCode ?? StatusCodes.Status200OK
                : httpContext.Response.StatusCode;

            var auditResult = statusCode switch
            {
                >= 200 and < 300 => AuditResult.Success,
                StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden => AuditResult.Denied,
                _ => AuditResult.Failure
            };

            var resourceId = httpContext.Items.TryGetValue(ResourceIdItemKey, out var explicitId)
                ? explicitId?.ToString()
                : httpContext.Request.RouteValues.TryGetValue("id", out var routeId)
                    ? routeId?.ToString()
                    : null;

            var entry = new AuditEntry(
                Guid.NewGuid(),
                timeProvider.GetUtcNow(),
                currentUser.UserId,
                currentUser.Username ?? "anonymous",
                descriptor.OperationType,
                descriptor.ResourceType,
                resourceId ?? string.Empty,
                httpContext.Items.TryGetValue(BeforeItemKey, out var before) ? before?.ToString() : null,
                httpContext.Items.TryGetValue(AfterItemKey, out var after) ? after?.ToString() : null,
                currentUser.Source ?? string.Empty,
                currentUser.TraceId,
                auditResult,
                auditResult == AuditResult.Success ? null : $"status={statusCode}",
                httpContext.Request.Method,
                httpContext.Request.Path.Value);

            await auditStore.AddAsync(entry, httpContext.RequestAborted);
            await auditStore.SaveChangesAsync(httpContext.RequestAborted);
        }
        catch (OperationCanceledException) when (httpContext.RequestAborted.IsCancellationRequested)
        {
            // The client went away during the audited operation; no audit entry
            // is needed and this is not a server error.
        }
        catch (Exception exception)
        {
            // Auditing must never break the operation it records.
            httpContext.RequestServices
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger<AuditEndpointFilter>()
                .LogError(exception, "Failed to write the audit entry for {OperationType}.", descriptor.OperationType);
        }

        return result;
    }
}

internal static class AuditEndpointExtensions
{
    public static RouteHandlerBuilder WithAudit(
        this RouteHandlerBuilder builder,
        string operationType,
        string resourceType) =>
        builder
            .AddEndpointFilter<AuditEndpointFilter>()
            .WithMetadata(new AuditDescriptor(operationType, resourceType));
}
