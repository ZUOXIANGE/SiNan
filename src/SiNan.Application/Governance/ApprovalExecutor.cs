using System.Text.Json;
using SiNan.Application.Authorization;
using SiNan.Application.Configuration;
using SiNan.Application.Registry;
using SiNan.Domain.Configuration;
using SiNan.Domain.Governance;
using SiNan.Shared.Diagnostics;
using SiNan.Shared.Results;

namespace SiNan.Application.Governance;

public sealed record PublishConfigPayload(Guid ScopeId, string? Name, string? Comment, string? BranchName);

public sealed record RollbackConfigPayload(Guid ScopeId, long TargetVersion, string? Comment);

public sealed record UpdateConfigPayload(Guid ScopeId, string Key, string Value, ConfigItemType Type, string? Comment);

public sealed record RegisterInstancePayload(
    Guid ServiceId,
    string Ip,
    int Port,
    double Weight,
    bool Enabled,
    bool Ephemeral,
    string? ClusterName,
    IReadOnlyDictionary<string, string>? Metadata);

public sealed record DeregisterInstancePayload(Guid ServiceId, string Ip, int Port, string? Cluster);

/// <summary>
/// Executes an approved request. The approver must still hold the permission the
/// operation requires, so an approval never grants more than the approver has.
/// </summary>
public sealed class ApprovalExecutor(
    ApprovalService approvals,
    ConfigService configuration,
    RegistryService registry,
    AuthorizationEvaluator evaluator)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<Result<ApprovalSummary>> ExecuteAsync(
        Guid id,
        Guid actorId,
        string actorName,
        CancellationToken cancellationToken = default) =>
        SiNanActivities.TraceResultAsync(
            "approval.execute",
            () => ExecuteCoreAsync(id, actorId, actorName, cancellationToken),
            ("approval.id", id));

    private async Task<Result<ApprovalSummary>> ExecuteCoreAsync(
        Guid id,
        Guid actorId,
        string actorName,
        CancellationToken cancellationToken = default)
    {
        var current = await approvals.GetAsync(id, cancellationToken);
        if (!current.IsSuccess)
        {
            return current;
        }

        var request = current.Value;

        if (request.Status != ApprovalStatus.Approved)
        {
            return Result<ApprovalSummary>.Failure(
                Error.Conflict("approval.not_approved", "The request must be approved before it can be executed."));
        }

        var (permission, action) = RequiredPermission(request.Operation);
        var decision = await evaluator.EvaluateAsync(
            new AuthorizationRequest(actorId, permission, request.ResourceType, request.ResourceId, action),
            cancellationToken);

        if (!decision.Allowed)
        {
            return Result<ApprovalSummary>.Failure(
                Error.Forbidden("approval.permission_denied", $"Permission '{permission}' is required ({decision.Reason})."));
        }

        Result<string> outcome;

        try
        {
            outcome = await RunAsync(request, actorName, cancellationToken);
        }
        catch (Exception exception)
        {
            outcome = Result<string>.Failure(Error.Unavailable("approval.execution_failed", exception.Message));
        }

        if (!outcome.IsSuccess)
        {
            await approvals.MarkFailedAsync(id, outcome.Error.Message, cancellationToken);
            return Result<ApprovalSummary>.Failure(outcome.Error);
        }

        return await approvals.MarkExecutedAsync(id, outcome.Value, cancellationToken);
    }

    /// <summary>Permission and resource action an operation requires.</summary>
    public static (string Permission, GrantAction Action) RequiredPermission(ApprovalOperation operation) => operation switch
    {
        ApprovalOperation.UpdateConfig => (PermissionCodes.ConfigEdit, GrantAction.Edit),
        ApprovalOperation.PublishConfig => (PermissionCodes.ConfigPublish, GrantAction.Publish),
        ApprovalOperation.RollbackConfig => (PermissionCodes.ConfigRollback, GrantAction.Rollback),
        ApprovalOperation.RegisterInstance => (PermissionCodes.RegistryManage, GrantAction.Manage),
        ApprovalOperation.DeregisterInstance => (PermissionCodes.RegistryManage, GrantAction.Manage),
        _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, "Unknown approval operation.")
    };

    private async Task<Result<string>> RunAsync(
        ApprovalSummary request,
        string actorName,
        CancellationToken cancellationToken)
    {
        switch (request.Operation)
        {
            case ApprovalOperation.PublishConfig:
            {
                var payload = Deserialize<PublishConfigPayload>(request.PayloadJson);
                var result = await configuration.PublishAsync(
                    payload.ScopeId,
                    payload.Name ?? string.Empty,
                    payload.Comment ?? string.Empty,
                    actorName,
                    payload.BranchName,
                    cancellationToken);

                return result.IsSuccess
                    ? Result<string>.Success(JsonSerializer.Serialize(result.Value, Json))
                    : Result<string>.Failure(result.Error);
            }

            case ApprovalOperation.RollbackConfig:
            {
                var payload = Deserialize<RollbackConfigPayload>(request.PayloadJson);
                var result = await configuration.RollbackAsync(
                    payload.ScopeId,
                    payload.TargetVersion,
                    payload.Comment ?? string.Empty,
                    actorName,
                    cancellationToken);

                return result.IsSuccess
                    ? Result<string>.Success(JsonSerializer.Serialize(result.Value, Json))
                    : Result<string>.Failure(result.Error);
            }

            case ApprovalOperation.UpdateConfig:
            {
                var payload = Deserialize<UpdateConfigPayload>(request.PayloadJson);
                var result = await configuration.UpsertItemAsync(
                    payload.ScopeId,
                    payload.Key,
                    payload.Value,
                    payload.Type,
                    payload.Comment ?? string.Empty,
                    actorName,
                    cancellationToken);

                return result.IsSuccess
                    ? Result<string>.Success(JsonSerializer.Serialize(result.Value, Json))
                    : Result<string>.Failure(result.Error);
            }

            case ApprovalOperation.RegisterInstance:
            {
                var payload = Deserialize<RegisterInstancePayload>(request.PayloadJson);
                var service = await registry.GetServiceAsync(payload.ServiceId, cancellationToken);
                if (!service.IsSuccess)
                {
                    return Result<string>.Failure(service.Error);
                }

                var result = await registry.RegisterInstanceAsync(
                    new RegisterInstanceRequest(
                        service.Value.NamespaceId,
                        service.Value.GroupName,
                        service.Value.ServiceName,
                        payload.Ip,
                        payload.Port,
                        payload.Weight,
                        payload.Enabled,
                        payload.Ephemeral,
                        payload.ClusterName ?? "DEFAULT",
                        payload.Metadata ?? new Dictionary<string, string>()),
                    cancellationToken);

                return result.IsSuccess
                    ? Result<string>.Success(JsonSerializer.Serialize(result.Value, Json))
                    : Result<string>.Failure(result.Error);
            }

            case ApprovalOperation.DeregisterInstance:
            {
                var payload = Deserialize<DeregisterInstancePayload>(request.PayloadJson);
                var service = await registry.GetServiceAsync(payload.ServiceId, cancellationToken);
                if (!service.IsSuccess)
                {
                    return Result<string>.Failure(service.Error);
                }

                var result = await registry.DeregisterInstanceAsync(
                    service.Value.NamespaceId,
                    service.Value.GroupName,
                    service.Value.ServiceName,
                    payload.Ip,
                    payload.Port,
                    payload.Cluster ?? "DEFAULT",
                    cancellationToken);

                return result.IsSuccess
                    ? Result<string>.Success(JsonSerializer.Serialize(new { deregistered = true }, Json))
                    : Result<string>.Failure(result.Error);
            }

            default:
                return Result<string>.Failure(
                    Error.Validation("approval.unknown_operation", $"Unknown operation {request.Operation}."));
        }
    }

    private static T Deserialize<T>(string payloadJson) =>
        JsonSerializer.Deserialize<T>(payloadJson, Json)
        ?? throw new InvalidOperationException($"The payload could not be read as {typeof(T).Name}.");
}
