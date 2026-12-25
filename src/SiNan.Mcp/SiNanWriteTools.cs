using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using SiNan.Application.Abstractions;
using SiNan.Application.Governance;
using SiNan.Domain.Configuration;
using SiNan.Domain.Governance;

namespace SiNan.Mcp;

/// <summary>
/// Controlled write tools (ADR-0010). None of them changes state: each one
/// creates an approval request, and the operation only runs after a second
/// person approves it. The caller must already hold the permission the
/// operation requires.
/// </summary>
[McpServerToolType]
public sealed class SiNanWriteTools(
    McpToolGuard guard,
    ApprovalService approvals,
    ICurrentUser currentUser)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [McpServerTool]
    [Description("Requests a configuration item update. The change is applied only after a second person approves it.")]
    public Task<McpToolResponse> update_config(
        [Description("The scope identifier.")] Guid scopeId,
        [Description("The item key.")] string key,
        [Description("The new value.")] string value,
        [Description("The item type: String, Number, Boolean or Json.")] string type = "String",
        [Description("An optional comment stored with the item.")] string? comment = null,
        [Description("Why the change is needed.")] string? reason = null,
        CancellationToken cancellationToken = default) =>
        RequestAsync(
            "update_config",
            ApprovalOperation.UpdateConfig,
            ResourceType.Namespace,
            scopeId.ToString(),
            new UpdateConfigPayload(
                scopeId,
                key,
                value,
                Enum.TryParse<ConfigItemType>(type, ignoreCase: true, out var parsed) ? parsed : ConfigItemType.String,
                comment),
            reason,
            cancellationToken);

    [McpServerTool]
    [Description("Requests a configuration publish. The release is created only after a second person approves it.")]
    public Task<McpToolResponse> publish_config(
        [Description("The scope identifier.")] Guid scopeId,
        [Description("The release name.")] string? name = null,
        [Description("A comment stored with the release.")] string? comment = null,
        [Description("An optional gray branch to publish into.")] string? branchName = null,
        [Description("Why the release is needed.")] string? reason = null,
        CancellationToken cancellationToken = default) =>
        RequestAsync(
            "publish_config",
            ApprovalOperation.PublishConfig,
            ResourceType.Namespace,
            scopeId.ToString(),
            new PublishConfigPayload(scopeId, name, comment, branchName),
            reason,
            cancellationToken);

    [McpServerTool]
    [Description("Requests a configuration rollback. The rollback runs only after a second person approves it.")]
    public Task<McpToolResponse> rollback_config(
        [Description("The scope identifier.")] Guid scopeId,
        [Description("The version to roll back to.")] long targetVersion,
        [Description("A comment stored with the rollback.")] string? comment = null,
        [Description("Why the rollback is needed.")] string? reason = null,
        CancellationToken cancellationToken = default) =>
        RequestAsync(
            "rollback_config",
            ApprovalOperation.RollbackConfig,
            ResourceType.Namespace,
            scopeId.ToString(),
            new RollbackConfigPayload(scopeId, targetVersion, comment),
            reason,
            cancellationToken);

    [McpServerTool]
    [Description("Requests an instance registration. The instance is registered only after a second person approves it.")]
    public Task<McpToolResponse> register_instance(
        [Description("The service identifier.")] Guid serviceId,
        [Description("The instance IP.")] string ip,
        [Description("The instance port.")] int port,
        [Description("The instance weight.")] double weight = 1.0,
        [Description("Whether the instance is enabled.")] bool enabled = true,
        [Description("Whether the instance is ephemeral.")] bool ephemeral = true,
        [Description("The cluster name.")] string? clusterName = null,
        [Description("Why the registration is needed.")] string? reason = null,
        CancellationToken cancellationToken = default) =>
        RequestAsync(
            "register_instance",
            ApprovalOperation.RegisterInstance,
            ResourceType.Service,
            serviceId.ToString(),
            new RegisterInstancePayload(serviceId, ip, port, weight, enabled, ephemeral, clusterName, null),
            reason,
            cancellationToken);

    [McpServerTool]
    [Description("Requests an instance deregistration. The instance is removed only after a second person approves it.")]
    public Task<McpToolResponse> deregister_instance(
        [Description("The service identifier.")] Guid serviceId,
        [Description("The instance IP.")] string ip,
        [Description("The instance port.")] int port,
        [Description("The cluster name.")] string? cluster = null,
        [Description("Why the deregistration is needed.")] string? reason = null,
        CancellationToken cancellationToken = default) =>
        RequestAsync(
            "deregister_instance",
            ApprovalOperation.DeregisterInstance,
            ResourceType.Service,
            serviceId.ToString(),
            new DeregisterInstancePayload(serviceId, ip, port, cluster),
            reason,
            cancellationToken);

    private Task<McpToolResponse> RequestAsync(
        string toolName,
        ApprovalOperation operation,
        ResourceType resourceType,
        string resourceId,
        object payload,
        string? reason,
        CancellationToken cancellationToken)
    {
        var (permission, action) = ApprovalExecutor.RequiredPermission(operation);

        return guard.RunAsync(
            toolName,
            permission,
            resourceType,
            resourceId,
            action,
            async () =>
            {
                if (currentUser.UserId is null)
                {
                    throw new InvalidOperationException("Authentication is required.");
                }

                var result = await approvals.CreateAsync(
                    operation,
                    resourceType,
                    resourceId,
                    JsonSerializer.Serialize(payload, Json),
                    currentUser.UserId.Value,
                    currentUser.Username ?? "unknown",
                    reason ?? string.Empty,
                    1,
                    cancellationToken);

                if (!result.IsSuccess)
                {
                    throw new InvalidOperationException(result.Error.Message);
                }

                return new
                {
                    approvalId = result.Value,
                    status = nameof(ApprovalStatus.Pending),
                    executed = false,
                    message =
                        "The operation was NOT executed. A second person must approve it at "
                        + $"POST /api/v1/approvals/{result.Value}/approve."
                };
            },
            cancellationToken);
    }
}
