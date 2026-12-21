using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SiNan.Application.Abstractions;
using SiNan.Application.Authorization;
using SiNan.Application.Configuration;
using SiNan.Domain.Configuration;
using SiNan.Domain.Governance;

namespace SiNan.Compatibility.Apollo;

public sealed record ApolloAppDto(string AppId, string? Name, string? OrgId, string? OrgName, string? OwnerName, string? OwnerEmail);

public sealed record ApolloNamespaceDto(string NamespaceName, string? AppId, string? ClusterName, string? Format, bool IsPublic = false);

public sealed record ApolloItemDto(
    Guid? Id,
    Guid? NamespaceId,
    string Key,
    int Type,
    string Value,
    string? Comment,
    int LineNum);

public sealed record ApolloGrayRuleItemDto(string ClientAppId, IReadOnlyList<string> ClientIpList, IReadOnlyList<string> ClientLabelList);

public sealed record ApolloGrayRuleDto(
    string? AppId,
    string? ClusterName,
    string? NamespaceName,
    string BranchName,
    IReadOnlyList<ApolloGrayRuleItemDto> RuleItems,
    Guid? ReleaseId);

/// <summary>
/// Apollo admin service compatibility subset: apps, namespaces, items, releases,
/// rollback and gray branches. Requests are authenticated with the platform
/// identity (or a configured static admin token) and authorised with the same
/// permission codes and resource grants as the management API.
/// </summary>
public static class ApolloAdminEndpoints
{
    public static IEndpointRouteBuilder MapApolloAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup(string.Empty);

        admin.MapGet("/apps", async (
            HttpContext context,
            ApolloConfigQueryService query,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var authorization = await AuthorizeGlobalAsync(context, GrantAction.View, PermissionCodes.ConfigView, cancellationToken);
            if (authorization is not null)
            {
                return authorization;
            }

            var environment = ResolveEnvironment(context, options.Value);
            var scopes = await query.ListScopesAsync(environment, appId: null, cancellationToken);
            var apps = scopes
                .Where(scope => scope.AppId is not null)
                .Select(scope => scope.AppId!)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(appId => appId, StringComparer.Ordinal)
                .Select(appId => new ApolloAppDto(appId, appId, null, null, null, null))
                .ToArray();

            return Results.Json(apps);
        });

        admin.MapGet("/apps/{appId}", async (
            HttpContext context,
            string appId,
            ApolloConfigQueryService query,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var authorization = await AuthorizeGlobalAsync(context, GrantAction.View, PermissionCodes.ConfigView, cancellationToken);
            if (authorization is not null)
            {
                return authorization;
            }

            var environment = ResolveEnvironment(context, options.Value);
            var scopes = await query.ListScopesAsync(environment, appId, cancellationToken);
            return scopes.Count == 0
                ? Results.NotFound()
                : Results.Json(new ApolloAppDto(appId, appId, null, null, null, null));
        });

        admin.MapPost("/apps", async (
            HttpContext context,
            ApolloAppDto request,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var environment = ResolveEnvironment(context, options.Value);
            var authorization = await AuthorizeGlobalAsync(
                context,
                GrantAction.Edit,
                PermissionCodes.ConfigEdit,
                cancellationToken);

            if (authorization is not null)
            {
                return authorization;
            }

            var result = await configuration.CreateApolloScopeAsync(
                request.AppId,
                environment,
                ConfigScope.DefaultCluster,
                "application",
                ConfigFormat.Properties,
                isPublic: false,
                cancellationToken);

            return result.IsSuccess
                ? Results.Json(request)
                : Results.BadRequest(new { message = result.Error.Message });
        });

        admin.MapGet("/apps/{appId}/clusters/{clusterName}/namespaces", async (
            HttpContext context,
            string appId,
            string clusterName,
            ApolloConfigQueryService query,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var authorization = await AuthorizeGlobalAsync(context, GrantAction.View, PermissionCodes.ConfigView, cancellationToken);
            if (authorization is not null)
            {
                return authorization;
            }

            var environment = ResolveEnvironment(context, options.Value);
            var scopes = await query.ListScopesAsync(environment, appId, cancellationToken);

            var namespaces = scopes
                .Where(scope => scope.Cluster == clusterName)
                .Select(scope => new ApolloNamespaceDto(
                    scope.NamespaceName ?? string.Empty,
                    scope.AppId,
                    scope.Cluster,
                    scope.Format.ToString(),
                    scope.IsPublic))
                .ToArray();

            return Results.Json(namespaces);
        });

        admin.MapPost("/apps/{appId}/clusters/{clusterName}/namespaces", async (
            HttpContext context,
            string appId,
            string clusterName,
            ApolloNamespaceDto request,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var environment = ResolveEnvironment(context, options.Value);
            var authorization = await AuthorizeGlobalAsync(
                context,
                GrantAction.Edit,
                PermissionCodes.ConfigEdit,
                cancellationToken);

            if (authorization is not null)
            {
                return authorization;
            }

            var format = Enum.TryParse<ConfigFormat>(request.Format, ignoreCase: true, out var parsed)
                ? parsed
                : ConfigFormat.Properties;

            var result = await configuration.CreateApolloScopeAsync(
                appId,
                environment,
                clusterName,
                request.NamespaceName,
                format,
                request.IsPublic,
                cancellationToken);

            return result.IsSuccess
                ? Results.Json(request)
                : Results.BadRequest(new { message = result.Error.Message });
        });

        admin.MapGet("/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/items", async (
            HttpContext context,
            string appId,
            string clusterName,
            string namespaceName,
            ApolloConfigQueryService query,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var resolved = await ResolveAsync(
                context, query, options.Value, appId, clusterName, namespaceName,
                GrantAction.View, PermissionCodes.ConfigView, cancellationToken);

            if (resolved.Failure is not null)
            {
                return resolved.Failure;
            }

            var items = await configuration.ListItemsAsync(resolved.Scope!.Id, cancellationToken);
            return Results.Json(items.Select(item => ToItemDto(item, resolved.Scope.Id)).ToArray());
        });

        admin.MapPost("/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/items", async (
            HttpContext context,
            string appId,
            string clusterName,
            string namespaceName,
            ApolloItemDto request,
            ApolloConfigQueryService query,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var resolved = await ResolveAsync(
                context, query, options.Value, appId, clusterName, namespaceName,
                GrantAction.Edit, PermissionCodes.ConfigEdit, cancellationToken);

            if (resolved.Failure is not null)
            {
                return resolved.Failure;
            }

            var existing = await configuration.ListItemsAsync(resolved.Scope!.Id, cancellationToken);
            if (existing.Any(item => string.Equals(item.Key, request.Key, StringComparison.Ordinal)))
            {
                return Results.BadRequest(new { message = "item key already exists" });
            }

            var result = await configuration.UpsertItemAsync(
                resolved.Scope.Id,
                request.Key,
                request.Value,
                (ConfigItemType)request.Type,
                request.Comment ?? string.Empty,
                ResolveOperator(context),
                cancellationToken);

            return result.IsSuccess
                ? Results.Json(ToItemDto(result.Value, resolved.Scope.Id))
                : Results.BadRequest(new { message = result.Error.Message });
        });

        admin.MapPut("/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/items/{itemId:guid}", async (
            HttpContext context,
            string appId,
            string clusterName,
            string namespaceName,
            Guid itemId,
            ApolloItemDto request,
            ApolloConfigQueryService query,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var resolved = await ResolveAsync(
                context, query, options.Value, appId, clusterName, namespaceName,
                GrantAction.Edit, PermissionCodes.ConfigEdit, cancellationToken);

            if (resolved.Failure is not null)
            {
                return resolved.Failure;
            }

            var result = await configuration.UpdateItemByIdAsync(
                itemId,
                request.Value,
                (ConfigItemType)request.Type,
                request.Comment ?? string.Empty,
                ResolveOperator(context),
                cancellationToken);

            return result.IsSuccess
                ? Results.Json(ToItemDto(result.Value, resolved.Scope!.Id))
                : Results.BadRequest(new { message = result.Error.Message });
        });

        admin.MapDelete("/items/{itemId:guid}", async (
            HttpContext context,
            Guid itemId,
            ConfigService configuration,
            CancellationToken cancellationToken) =>
        {
            var authorization = await AuthorizeGlobalAsync(
                context,
                GrantAction.Delete,
                PermissionCodes.ConfigDelete,
                cancellationToken);

            if (authorization is not null)
            {
                return authorization;
            }

            var result = await configuration.DeleteItemByIdAsync(itemId, cancellationToken);
            return result.IsSuccess ? Results.Ok() : Results.NotFound();
        });

        admin.MapPost("/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/releases", async (
            HttpContext context,
            string appId,
            string clusterName,
            string namespaceName,
            ApolloConfigQueryService query,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var branchName = context.Request.Query["branchName"].FirstOrDefault();
            var action = string.IsNullOrWhiteSpace(branchName) ? GrantAction.Publish : GrantAction.Publish;

            var resolved = await ResolveAsync(
                context, query, options.Value, appId, clusterName, namespaceName,
                action, PermissionCodes.ConfigPublish, cancellationToken);

            if (resolved.Failure is not null)
            {
                return resolved.Failure;
            }

            var result = await configuration.PublishAsync(
                resolved.Scope!.Id,
                context.Request.Query["name"].FirstOrDefault() ?? string.Empty,
                context.Request.Query["comment"].FirstOrDefault() ?? string.Empty,
                ResolveOperator(context),
                branchName,
                cancellationToken);

            return result.IsSuccess
                ? Results.Json(ToReleaseDto(result.Value, resolved.Scope))
                : Results.BadRequest(new { message = result.Error.Message });
        });

        admin.MapGet("/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/releases/latest", async (
            HttpContext context,
            string appId,
            string clusterName,
            string namespaceName,
            ApolloConfigQueryService query,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var resolved = await ResolveAsync(
                context, query, options.Value, appId, clusterName, namespaceName,
                GrantAction.View, PermissionCodes.ConfigView, cancellationToken);

            if (resolved.Failure is not null)
            {
                return resolved.Failure;
            }

            var result = await configuration.GetLatestReleaseAsync(resolved.Scope!.Id, cancellationToken);
            return result.IsSuccess
                ? Results.Json(ToReleaseDto(result.Value, resolved.Scope))
                : Results.NotFound();
        });

        admin.MapGet("/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/releases/all", async (
            HttpContext context,
            string appId,
            string clusterName,
            string namespaceName,
            ApolloConfigQueryService query,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var resolved = await ResolveAsync(
                context, query, options.Value, appId, clusterName, namespaceName,
                GrantAction.View, PermissionCodes.ConfigView, cancellationToken);

            if (resolved.Failure is not null)
            {
                return resolved.Failure;
            }

            var releases = await configuration.ListReleasesAsync(resolved.Scope!.Id, cancellationToken);
            return Results.Json(releases.Select(release => ToReleaseDto(release, resolved.Scope)).ToArray());
        });

        admin.MapGet("/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/releases/histories", async (
            HttpContext context,
            string appId,
            string clusterName,
            string namespaceName,
            ApolloConfigQueryService query,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var resolved = await ResolveAsync(
                context, query, options.Value, appId, clusterName, namespaceName,
                GrantAction.View, PermissionCodes.ConfigView, cancellationToken);

            if (resolved.Failure is not null)
            {
                return resolved.Failure;
            }

            var history = await configuration.ListHistoryAsync(resolved.Scope!.Id, cancellationToken);
            return Results.Json(history.Select(entry => new
            {
                entry.Id,
                appId = resolved.Scope.AppId,
                clusterName = resolved.Scope.Cluster,
                namespaceName = resolved.Scope.NamespaceName,
                entry.ReleaseId,
                entry.PreviousReleaseId,
                operation = entry.Operation.ToString(),
                entry.OperationContext,
                @operator = entry.Operator,
                dataChangeCreatedTime = entry.OccurredAt
            }).ToArray());
        });

        admin.MapPut("/releases/{releaseId:guid}/rollback", async (
            HttpContext context,
            Guid releaseId,
            ConfigService configuration,
            CancellationToken cancellationToken) =>
        {
            var authorization = await AuthorizeGlobalAsync(
                context,
                GrantAction.Rollback,
                PermissionCodes.ConfigRollback,
                cancellationToken);

            if (authorization is not null)
            {
                return authorization;
            }

            var toReleaseId = Guid.TryParse(context.Request.Query["toReleaseId"].FirstOrDefault(), out var parsed)
                ? parsed
                : releaseId;

            var result = await configuration.RollbackToReleaseAsync(
                toReleaseId,
                context.Request.Query["comment"].FirstOrDefault() ?? string.Empty,
                ResolveOperator(context),
                cancellationToken);

            return result.IsSuccess ? Results.Ok() : Results.BadRequest(new { message = result.Error.Message });
        });

        admin.MapPost("/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/branches", async (
            HttpContext context,
            string appId,
            string clusterName,
            string namespaceName,
            ApolloConfigQueryService query,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var resolved = await ResolveAsync(
                context, query, options.Value, appId, clusterName, namespaceName,
                GrantAction.Edit, PermissionCodes.ConfigEdit, cancellationToken);

            if (resolved.Failure is not null)
            {
                return resolved.Failure;
            }

            var branchName = context.Request.Query["branchName"].FirstOrDefault() ?? "gray";
            var result = await configuration.CreateBranchAsync(
                resolved.Scope!.Id,
                branchName,
                [],
                ResolveOperator(context),
                cancellationToken);

            return result.IsSuccess
                ? Results.Json(new { branchName })
                : Results.BadRequest(new { message = result.Error.Message });
        });

        admin.MapGet("/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/branches", async (
            HttpContext context,
            string appId,
            string clusterName,
            string namespaceName,
            ApolloConfigQueryService query,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var resolved = await ResolveAsync(
                context, query, options.Value, appId, clusterName, namespaceName,
                GrantAction.View, PermissionCodes.ConfigView, cancellationToken);

            if (resolved.Failure is not null)
            {
                return resolved.Failure;
            }

            var branches = await configuration.ListBranchesAsync(resolved.Scope!.Id, cancellationToken);
            return Results.Json(branches.Select(branch => new
            {
                appId = resolved.Scope.AppId,
                clusterName = resolved.Scope.Cluster,
                namespaceName = resolved.Scope.NamespaceName,
                branchName = branch.BranchName,
                branchStatus = branch.BranchStatus.ToString()
            }).ToArray());
        });

        admin.MapGet("/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/branches/{branchName}/rules", async (
            HttpContext context,
            string appId,
            string clusterName,
            string namespaceName,
            string branchName,
            ApolloConfigQueryService query,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var resolved = await ResolveAsync(
                context, query, options.Value, appId, clusterName, namespaceName,
                GrantAction.View, PermissionCodes.ConfigView, cancellationToken);

            if (resolved.Failure is not null)
            {
                return resolved.Failure;
            }

            var result = await configuration.GetGrayRuleAsync(resolved.Scope!.Id, branchName, cancellationToken);
            if (!result.IsSuccess)
            {
                return Results.NotFound();
            }

            var rule = result.Value;
            return Results.Json(new ApolloGrayRuleDto(
                resolved.Scope.AppId,
                resolved.Scope.Cluster,
                resolved.Scope.NamespaceName,
                rule.BranchName,
                rule.Rules
                    .Select(item => new ApolloGrayRuleItemDto(item.ClientAppId, item.ClientIpList, item.ClientLabelList))
                    .ToArray(),
                rule.ReleaseId));
        });

        admin.MapPut("/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/branches/{branchName}/rules", async (
            HttpContext context,
            string appId,
            string clusterName,
            string namespaceName,
            string branchName,
            ApolloGrayRuleDto request,
            ApolloConfigQueryService query,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var resolved = await ResolveAsync(
                context, query, options.Value, appId, clusterName, namespaceName,
                GrantAction.Edit, PermissionCodes.ConfigEdit, cancellationToken);

            if (resolved.Failure is not null)
            {
                return resolved.Failure;
            }

            var rules = request.RuleItems
                .Select(item => new GrayReleaseRuleItem(item.ClientAppId, item.ClientIpList, item.ClientLabelList))
                .ToArray();

            var result = await configuration.UpdateGrayRuleAsync(
                resolved.Scope!.Id,
                branchName,
                rules,
                ResolveOperator(context),
                cancellationToken);

            return result.IsSuccess ? Results.Ok() : Results.BadRequest(new { message = result.Error.Message });
        });

        admin.MapDelete("/apps/{appId}/clusters/{clusterName}/namespaces/{namespaceName}/branches/{branchName}", async (
            HttpContext context,
            string appId,
            string clusterName,
            string namespaceName,
            string branchName,
            ApolloConfigQueryService query,
            ConfigService configuration,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var resolved = await ResolveAsync(
                context, query, options.Value, appId, clusterName, namespaceName,
                GrantAction.Delete, PermissionCodes.ConfigDelete, cancellationToken);

            if (resolved.Failure is not null)
            {
                return resolved.Failure;
            }

            var result = await configuration.AbandonBranchAsync(
                resolved.Scope!.Id,
                branchName,
                ResolveOperator(context),
                cancellationToken);

            return result.IsSuccess ? Results.Ok() : Results.NotFound();
        });

        return endpoints;
    }

    private static async Task<(ConfigScope? Scope, IResult? Failure)> ResolveAsync(
        HttpContext context,
        ApolloConfigQueryService query,
        ApolloOptions options,
        string appId,
        string clusterName,
        string namespaceName,
        GrantAction action,
        string permissionCode,
        CancellationToken cancellationToken)
    {
        var environment = ResolveEnvironment(context, options);
        var scope = await query.FindScopeAsync(appId, environment, clusterName, namespaceName, cancellationToken);

        if (scope is null)
        {
            return (null, Results.NotFound());
        }

        var failure = await AuthorizeAsync(context, scope, action, permissionCode, cancellationToken);
        return failure is null ? (scope, null) : (null, failure);
    }

    private static async Task<IResult?> AuthorizeAsync(
        HttpContext context,
        ConfigScope scope,
        GrantAction action,
        string permissionCode,
        CancellationToken cancellationToken)
    {
        var services = context.RequestServices;
        var options = services.GetRequiredService<IOptions<ApolloOptions>>().Value;
        var header = context.Request.Headers.Authorization.FirstOrDefault();

        if (!string.IsNullOrEmpty(header) && options.AdminTokens.Contains(header, StringComparer.Ordinal))
        {
            return null;
        }

        var currentUser = services.GetRequiredService<ICurrentUser>();
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "unauthenticated",
                detail: "Authentication is required.");
        }

        var evaluator = services.GetRequiredService<AuthorizationEvaluator>();
        var (resourceType, resourceId) = scope.GetAuthorizationResource();
        var decision = await evaluator.EvaluateAsync(
            new AuthorizationRequest(currentUser.UserId.Value, permissionCode, resourceType, resourceId, action),
            cancellationToken);

        return decision.Allowed
            ? null
            : Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "forbidden",
                detail: $"Permission '{permissionCode}' or a matching resource grant is required ({decision.Reason}).");
    }

    private static Task<IResult?> AuthorizeGlobalAsync(
        HttpContext context,
        GrantAction action,
        string permissionCode,
        CancellationToken cancellationToken)
    {
        var services = context.RequestServices;
        var options = services.GetRequiredService<IOptions<ApolloOptions>>().Value;
        var header = context.Request.Headers.Authorization.FirstOrDefault();

        if (!string.IsNullOrEmpty(header) && options.AdminTokens.Contains(header, StringComparer.Ordinal))
        {
            return Task.FromResult<IResult?>(null);
        }

        var currentUser = services.GetRequiredService<ICurrentUser>();
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            return Task.FromResult<IResult?>(Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "unauthenticated",
                detail: "Authentication is required."));
        }

        var evaluator = services.GetRequiredService<AuthorizationEvaluator>();
        return EvaluateAsync(evaluator, currentUser.UserId.Value, permissionCode, action, cancellationToken);
    }

    private static async Task<IResult?> EvaluateAsync(
        AuthorizationEvaluator evaluator,
        Guid userId,
        string permissionCode,
        GrantAction action,
        CancellationToken cancellationToken)
    {
        var decision = await evaluator.EvaluateAsync(
            new AuthorizationRequest(userId, permissionCode, Action: action),
            cancellationToken);

        return decision.Allowed
            ? null
            : Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "forbidden",
                detail: $"Permission '{permissionCode}' is required ({decision.Reason}).");
    }

    private static ApolloItemDto ToItemDto(ConfigItemSummary item, Guid scopeId) => new(
        item.Id,
        scopeId,
        item.Key,
        (int)item.Type,
        item.Value,
        item.Comment,
        item.LineNumber);

    private static object ToReleaseDto(ConfigReleaseSummary release, ConfigScope scope) => new
    {
        id = release.Id,
        appId = scope.AppId,
        clusterName = scope.Cluster,
        namespaceName = scope.NamespaceName,
        releaseKey = release.ReleaseKey,
        name = release.Name,
        comment = release.Comment,
        configurations = release.ConfigurationsJson,
        isAbandoned = release.IsAbandoned,
        branchName = (string?)null,
        dataChangeCreatedBy = release.PublishedBy,
        dataChangeCreatedTime = release.PublishedAt
    };

    private static string ResolveEnvironment(HttpContext context, ApolloOptions options) =>
        context.Request.Query["env"].FirstOrDefault() is { Length: > 0 } queryEnvironment
            ? queryEnvironment
            : options.DefaultEnvironment;

    private static string ResolveOperator(HttpContext context) =>
        context.Request.Query["operator"].FirstOrDefault()
        ?? context.RequestServices.GetRequiredService<ICurrentUser>().Username
        ?? "apollo-admin";
}
