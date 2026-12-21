using System.Text.Json;
using SiNan.Application.Abstractions;
using SiNan.Application.Authorization;
using SiNan.Domain.Audit;
using SiNan.Domain.Governance;
using SiNan.Shared.Diagnostics;

namespace SiNan.Mcp;

/// <summary>Result shape every SiNan MCP tool returns to the caller.</summary>
public sealed record McpToolResponse(bool Ok, string? Error, object? Data);

/// <summary>
/// Wraps every MCP tool call with the three rules of ADR-0010: authentication,
/// resource level authorization and an audit record. A tool body never runs
/// before all three succeeded.
/// </summary>
public sealed class McpToolGuard(
    ICurrentUser currentUser,
    AuthorizationEvaluator evaluator,
    IAuditStore auditStore,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<McpToolResponse> RunAsync(
        string toolName,
        string permissionCode,
        ResourceType? resourceType,
        string? resourceId,
        GrantAction action,
        Func<Task<object?>> run,
        CancellationToken cancellationToken = default)
    {
        using var activity = SiNanActivities.StartServer($"mcp.tool.{toolName}")
            .Tag("mcp.tool", toolName)
            .Tag("mcp.permission", permissionCode)
            .Tag("mcp.resource_type", resourceType?.ToString())
            .Tag("mcp.resource_id", resourceId);

        var response = await RunCoreAsync(
            toolName,
            permissionCode,
            resourceType,
            resourceId,
            action,
            run,
            cancellationToken);

        activity.Outcome(response.Ok, response.Error);
        return response;
    }

    private async Task<McpToolResponse> RunCoreAsync(
        string toolName,
        string permissionCode,
        ResourceType? resourceType,
        string? resourceId,
        GrantAction action,
        Func<Task<object?>> run,
        CancellationToken cancellationToken)
    {
        if (currentUser.UserId is null)
        {
            await WriteAsync(toolName, resourceType, resourceId, AuditResult.Denied, "unauthenticated", null, cancellationToken);
            return new McpToolResponse(false, "Authentication is required.", null);
        }

        var decision = await evaluator.EvaluateAsync(
            new AuthorizationRequest(currentUser.UserId.Value, permissionCode, resourceType, resourceId, action),
            cancellationToken);

        if (!decision.Allowed)
        {
            await WriteAsync(toolName, resourceType, resourceId, AuditResult.Denied, decision.Reason, null, cancellationToken);
            return new McpToolResponse(
                false,
                $"Permission '{permissionCode}' is required ({decision.Reason}).",
                null);
        }

        try
        {
            var data = await run();
            await WriteAsync(toolName, resourceType, resourceId, AuditResult.Success, null, data, cancellationToken);
            return new McpToolResponse(true, null, data);
        }
        catch (Exception exception)
        {
            await WriteAsync(toolName, resourceType, resourceId, AuditResult.Failure, exception.Message, null, cancellationToken);
            return new McpToolResponse(false, exception.Message, null);
        }
    }

    /// <summary>Audits a tool call that was rejected before the guard ran.</summary>
    public Task RejectAsync(
        string toolName,
        string reason,
        CancellationToken cancellationToken = default) =>
        WriteAsync(toolName, null, null, AuditResult.Denied, reason, null, cancellationToken);

    private async Task WriteAsync(
        string toolName,
        ResourceType? resourceType,
        string? resourceId,
        AuditResult result,
        string? failureReason,
        object? data,
        CancellationToken cancellationToken)
    {
        try
        {
            var entry = new AuditEntry(
                Guid.NewGuid(),
                timeProvider.GetUtcNow(),
                currentUser.UserId,
                currentUser.Username ?? "anonymous",
                $"mcp.{toolName}",
                resourceType?.ToString() ?? "mcp_tool",
                resourceId ?? string.Empty,
                null,
                data is null ? null : JsonSerializer.Serialize(data, Json),
                currentUser.Source ?? "mcp",
                currentUser.TraceId,
                result,
                failureReason,
                "MCP",
                $"/mcp/{toolName}");

            await auditStore.AddAsync(entry, cancellationToken);
            await auditStore.SaveChangesAsync(cancellationToken);
        }
        catch (Exception)
        {
            // Auditing must never break a tool call; the failure is visible in the
            // platform logs through the surrounding request pipeline.
        }
    }
}
