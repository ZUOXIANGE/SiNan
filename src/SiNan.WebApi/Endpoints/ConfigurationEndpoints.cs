using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SiNan.Application.Abstractions;
using SiNan.Application.Authorization;
using SiNan.Application.Configuration;
using SiNan.Domain.Configuration;
using SiNan.Domain.Governance;
using SiNan.WebApi.Auditing;
using SiNan.WebApi.Authentication;

namespace SiNan.WebApi.Endpoints;

public sealed record CreateApolloScopeRequest(
    string AppId,
    string Environment,
    string? Cluster,
    string Namespace,
    ConfigFormat Format);

public sealed record CreateNacosScopeRequest(string? NamespaceId, string? Group, string DataId, ConfigFormat Format);

public sealed record UpsertItemRequest(string Value, ConfigItemType Type, string? Comment);

public sealed record SetContentRequest(string Content);

public sealed record PublishRequest(string? Name, string? Comment);

public sealed record RollbackRequest(long TargetVersion, string? Comment);

public static class ConfigurationEndpoints
{
    public static IEndpointRouteBuilder MapConfigurationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/config/scopes");

        group.MapGet("/", async (ConfigService configuration, CancellationToken cancellationToken) =>
                Results.Ok(await configuration.ListScopesAsync(cancellationToken)))
            .WithAudit("config.scope.list", "config_scope")
            .RequireConfigPermission(PermissionCodes.ConfigView, GrantAction.View);

        group.MapPost("/apollo", async (
                CreateApolloScopeRequest request,
                ConfigService configuration,
                CancellationToken cancellationToken) =>
            {
                var result = await configuration.CreateApolloScopeAsync(
                    request.AppId,
                    request.Environment,
                    request.Cluster ?? ConfigScope.DefaultCluster,
                    request.Namespace,
                    request.Format,
                    cancellationToken);

                return result.ToHttpResult(scopeId => Results.Created($"/api/v1/config/scopes/{scopeId}", new { scopeId }));
            })
            .WithAudit("config.scope.create", "config_scope")
            .RequireConfigPermission(PermissionCodes.ConfigEdit, GrantAction.Edit);

        group.MapPost("/nacos", async (
                CreateNacosScopeRequest request,
                ConfigService configuration,
                CancellationToken cancellationToken) =>
            {
                var result = await configuration.CreateNacosScopeAsync(
                    request.NamespaceId ?? ConfigScope.PublicNamespaceId,
                    request.Group ?? ConfigScope.DefaultGroup,
                    request.DataId,
                    request.Format,
                    cancellationToken);

                return result.ToHttpResult(scopeId => Results.Created($"/api/v1/config/scopes/{scopeId}", new { scopeId }));
            })
            .WithAudit("config.scope.create", "config_scope")
            .RequireConfigPermission(PermissionCodes.ConfigEdit, GrantAction.Edit);

        group.MapGet("/{id:guid}", async (
                Guid id,
                ConfigService configuration,
                CancellationToken cancellationToken) =>
            {
                var result = await configuration.GetScopeAsync(id, cancellationToken);
                return result.ToHttpResult(Results.Ok);
            })
            .WithAudit("config.scope.get", "config_scope")
            .RequireConfigPermission(PermissionCodes.ConfigView, GrantAction.View);

        group.MapGet("/{id:guid}/items", async (
                Guid id,
                ConfigService configuration,
                CancellationToken cancellationToken) =>
                Results.Ok(await configuration.ListItemsAsync(id, cancellationToken)))
            .WithAudit("config.item.list", "config_item")
            .RequireConfigPermission(PermissionCodes.ConfigView, GrantAction.View);

        group.MapPut("/{id:guid}/items/{key}", async (
                Guid id,
                string key,
                UpsertItemRequest request,
                ConfigService configuration,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            {
                var result = await configuration.UpsertItemAsync(
                    id,
                    key,
                    request.Value,
                    request.Type,
                    request.Comment ?? string.Empty,
                    currentUser.Username ?? "unknown",
                    cancellationToken);

                return result.ToHttpResult(Results.Ok);
            })
            .WithAudit("config.item.upsert", "config_item")
            .RequireConfigPermission(PermissionCodes.ConfigEdit, GrantAction.Edit);

        group.MapDelete("/{id:guid}/items/{key}", async (
                Guid id,
                string key,
                ConfigService configuration,
                CancellationToken cancellationToken) =>
            {
                var result = await configuration.DeleteItemAsync(id, key, cancellationToken);
                return result.ToHttpResult();
            })
            .WithAudit("config.item.delete", "config_item")
            .RequireConfigPermission(PermissionCodes.ConfigDelete, GrantAction.Delete);

        group.MapPut("/{id:guid}/content", async (
                Guid id,
                SetContentRequest request,
                ConfigService configuration,
                CancellationToken cancellationToken) =>
            {
                var result = await configuration.SetDraftContentAsync(id, request.Content, cancellationToken);
                return result.ToHttpResult();
            })
            .WithAudit("config.content.set", "config_scope")
            .RequireConfigPermission(PermissionCodes.ConfigEdit, GrantAction.Edit);

        group.MapPost("/{id:guid}/publish", async (
                Guid id,
                PublishRequest request,
                ConfigService configuration,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            {
                var result = await configuration.PublishAsync(
                    id,
                    request.Name ?? string.Empty,
                    request.Comment ?? string.Empty,
                    currentUser.Username ?? "unknown",
                    cancellationToken);

                return result.ToHttpResult(Results.Ok);
            })
            .WithAudit("config.publish", "config_release")
            .RequireConfigPermission(PermissionCodes.ConfigPublish, GrantAction.Publish);

        group.MapPost("/{id:guid}/rollback", async (
                Guid id,
                RollbackRequest request,
                ConfigService configuration,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            {
                var result = await configuration.RollbackAsync(
                    id,
                    request.TargetVersion,
                    request.Comment ?? string.Empty,
                    currentUser.Username ?? "unknown",
                    cancellationToken);

                return result.ToHttpResult(Results.Ok);
            })
            .WithAudit("config.rollback", "config_release")
            .RequireConfigPermission(PermissionCodes.ConfigRollback, GrantAction.Rollback);

        group.MapGet("/{id:guid}/releases", async (
                Guid id,
                ConfigService configuration,
                CancellationToken cancellationToken) =>
                Results.Ok(await configuration.ListReleasesAsync(id, cancellationToken)))
            .WithAudit("config.release.list", "config_release")
            .RequireConfigPermission(PermissionCodes.ConfigView, GrantAction.View);

        group.MapGet("/{id:guid}/releases/latest", async (
                Guid id,
                ConfigService configuration,
                CancellationToken cancellationToken) =>
            {
                var result = await configuration.GetLatestReleaseAsync(id, cancellationToken);
                return result.ToHttpResult(Results.Ok);
            })
            .WithAudit("config.release.latest", "config_release")
            .RequireConfigPermission(PermissionCodes.ConfigView, GrantAction.View);

        group.MapGet("/{id:guid}/history", async (
                Guid id,
                ConfigService configuration,
                CancellationToken cancellationToken) =>
                Results.Ok(await configuration.ListHistoryAsync(id, cancellationToken)))
            .WithAudit("config.history.list", "config_release")
            .RequireConfigPermission(PermissionCodes.ConfigView, GrantAction.View);

        return endpoints;
    }
}
