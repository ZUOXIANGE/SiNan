using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SiNan.Application.Authorization;
using SiNan.Application.Registry;
using SiNan.Domain.Governance;
using SiNan.WebApi.Auditing;
using SiNan.WebApi.Authentication;
using SiNan.WebApi.Validation;

namespace SiNan.WebApi.Endpoints;

public sealed record CreateServiceRequest(
    string? NamespaceId,
    string? GroupName,
    string ServiceName,
    bool IsEphemeral = true);

public sealed record RegisterInstanceBody(
    string Ip,
    int Port,
    double Weight = 1.0,
    bool Enabled = true,
    bool Ephemeral = true,
    string? ClusterName = null,
    IReadOnlyDictionary<string, string>? Metadata = null);

public sealed record UpdateInstanceBody(
    string Ip,
    int Port,
    string? ClusterName,
    double Weight,
    bool Enabled,
    IReadOnlyDictionary<string, string>? Metadata);

public static class RegistryEndpoints
{
    public static IEndpointRouteBuilder MapRegistryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/registry/services");

        group.MapGet("/", async (
                string? namespaceId,
                RegistryService registry,
                CancellationToken cancellationToken) =>
                Results.Ok(await registry.ListServicesAsync(namespaceId, cancellationToken)))
            .WithAudit("registry.service.list", "service")
            .RequireRegistryPermission(PermissionCodes.RegistryView, GrantAction.View);

        group.MapPost("/", async (
                CreateServiceRequest request,
                RegistryService registry,
                CancellationToken cancellationToken) =>
            {
                var result = await registry.CreateServiceAsync(
                    request.NamespaceId ?? "public",
                    request.GroupName ?? "DEFAULT_GROUP",
                    request.ServiceName,
                    request.IsEphemeral,
                    cancellationToken);

                return result.ToHttpResult(service => Results.Created($"/api/v1/registry/services/{service.Id}", service));
            })
            .WithAudit("registry.service.create", "service")
            .RequireRegistryPermission(PermissionCodes.RegistryManage, GrantAction.Manage)
            .WithValidation<CreateServiceRequest>();

        group.MapGet("/{id:guid}", async (
                Guid id,
                RegistryService registry,
                CancellationToken cancellationToken) =>
            {
                var result = await registry.GetServiceAsync(id, cancellationToken);
                return result.ToHttpResult(Results.Ok);
            })
            .WithAudit("registry.service.get", "service")
            .RequireRegistryPermission(PermissionCodes.RegistryView, GrantAction.View);

        group.MapDelete("/{id:guid}", async (
                Guid id,
                RegistryService registry,
                CancellationToken cancellationToken) =>
            {
                var result = await registry.DeleteServiceAsync(id, cancellationToken);
                return result.ToHttpResult();
            })
            .WithAudit("registry.service.delete", "service")
            .RequireRegistryPermission(PermissionCodes.RegistryManage, GrantAction.Manage);

        group.MapGet("/{id:guid}/instances", async (
                Guid id,
                RegistryService registry,
                CancellationToken cancellationToken) =>
            {
                var service = await registry.GetServiceAsync(id, cancellationToken);
                if (!service.IsSuccess)
                {
                    return Results.NotFound();
                }

                var result = await registry.ListInstancesAsync(
                    service.Value.NamespaceId,
                    service.Value.GroupName,
                    service.Value.ServiceName,
                    cancellationToken);

                return result.ToHttpResult(Results.Ok);
            })
            .WithAudit("registry.instance.list", "instance")
            .RequireRegistryPermission(PermissionCodes.RegistryView, GrantAction.View);

        group.MapPost("/{id:guid}/instances", async (
                Guid id,
                RegisterInstanceBody request,
                RegistryService registry,
                CancellationToken cancellationToken) =>
            {
                var service = await registry.GetServiceAsync(id, cancellationToken);
                if (!service.IsSuccess)
                {
                    return Results.NotFound();
                }

                var result = await registry.RegisterInstanceAsync(
                    new RegisterInstanceRequest(
                        service.Value.NamespaceId,
                        service.Value.GroupName,
                        service.Value.ServiceName,
                        request.Ip,
                        request.Port,
                        request.Weight,
                        request.Enabled,
                        request.Ephemeral,
                        request.ClusterName ?? "DEFAULT",
                        request.Metadata ?? new Dictionary<string, string>()),
                    cancellationToken);

                return result.ToHttpResult(instance => Results.Created(
                    $"/api/v1/registry/services/{id}/instances/{instance.InstanceId}",
                    instance));
            })
            .WithAudit("registry.instance.register", "instance")
            .RequireRegistryPermission(PermissionCodes.RegistryManage, GrantAction.Manage)
            .WithValidation<RegisterInstanceBody>();

        group.MapDelete("/{id:guid}/instances", async (
                Guid id,
                string ip,
                int port,
                string? cluster,
                RegistryService registry,
                CancellationToken cancellationToken) =>
            {
                var service = await registry.GetServiceAsync(id, cancellationToken);
                if (!service.IsSuccess)
                {
                    return Results.NotFound();
                }

                var result = await registry.DeregisterInstanceAsync(
                    service.Value.NamespaceId,
                    service.Value.GroupName,
                    service.Value.ServiceName,
                    ip,
                    port,
                    cluster ?? "DEFAULT",
                    cancellationToken);

                return result.ToHttpResult();
            })
            .WithAudit("registry.instance.deregister", "instance")
            .RequireRegistryPermission(PermissionCodes.RegistryManage, GrantAction.Manage);

        group.MapPost("/{id:guid}/instances/heartbeat", async (
                Guid id,
                string ip,
                int port,
                string? cluster,
                RegistryService registry,
                CancellationToken cancellationToken) =>
            {
                var service = await registry.GetServiceAsync(id, cancellationToken);
                if (!service.IsSuccess)
                {
                    return Results.NotFound();
                }

                var result = await registry.HeartbeatAsync(
                    service.Value.NamespaceId,
                    service.Value.GroupName,
                    service.Value.ServiceName,
                    ip,
                    port,
                    cluster ?? "DEFAULT",
                    cancellationToken);

                return result.ToHttpResult(alive => Results.Ok(new { alive }));
            })
            .WithAudit("registry.instance.heartbeat", "instance")
            .RequireRegistryPermission(PermissionCodes.RegistryManage, GrantAction.Manage);

        group.MapPut("/{id:guid}/instances", async (
                Guid id,
                UpdateInstanceBody request,
                RegistryService registry,
                CancellationToken cancellationToken) =>
            {
                var service = await registry.GetServiceAsync(id, cancellationToken);
                if (!service.IsSuccess)
                {
                    return Results.NotFound();
                }

                var result = await registry.UpdateInstanceAsync(
                    service.Value.NamespaceId,
                    service.Value.GroupName,
                    service.Value.ServiceName,
                    request.Ip,
                    request.Port,
                    request.ClusterName ?? "DEFAULT",
                    request.Weight,
                    request.Enabled,
                    request.Metadata ?? new Dictionary<string, string>(),
                    cancellationToken);

                return result.ToHttpResult(Results.Ok);
            })
            .WithAudit("registry.instance.update", "instance")
            .RequireRegistryPermission(PermissionCodes.RegistryManage, GrantAction.Manage)
            .WithValidation<UpdateInstanceBody>();

        group.MapGet("/{id:guid}/discovery", async (
                Guid id,
                bool? healthyOnly,
                string? clusters,
                RegistryService registry,
                CancellationToken cancellationToken) =>
            {
                var service = await registry.GetServiceAsync(id, cancellationToken);
                if (!service.IsSuccess)
                {
                    return Results.NotFound();
                }

                var clusterList = string.IsNullOrWhiteSpace(clusters)
                    ? null
                    : clusters.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                var result = await registry.GetServiceInfoAsync(
                    service.Value.NamespaceId,
                    service.Value.GroupName,
                    service.Value.ServiceName,
                    clusterList,
                    healthyOnly ?? false,
                    cancellationToken);

                return result.ToHttpResult(Results.Ok);
            })
            .WithAudit("registry.discovery", "service")
            .RequireRegistryPermission(PermissionCodes.RegistryView, GrantAction.View);

        return endpoints;
    }
}
