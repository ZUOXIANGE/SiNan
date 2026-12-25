using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SiNan.Application.Abstractions;
using SiNan.Application.Configuration;
using SiNan.Domain.Configuration;
using SiNan.Shared.Diagnostics;

namespace SiNan.Compatibility.Apollo;

internal sealed record ApolloNotificationRequest(string NamespaceName, long? NotificationId);

/// <summary>
/// Apollo client facing endpoints: meta service, config read and long polling
/// notification. Behaviour follows Apollo v3.1.0 (see docs/research/apollo-protocol.md):
/// register before checking, 60s default timeout clamped to 1..90s, 304 on timeout
/// and on an unchanged release key, 404 for an unknown namespace and 400 for
/// malformed notifications.
/// </summary>
public static class ApolloEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapApolloCompatibilityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapClientEndpoints(endpoints, prefix: null);
        MapClientEndpoints(endpoints, prefix: "/apollo/{env}");
        return endpoints;
    }

    private static void MapClientEndpoints(IEndpointRouteBuilder endpoints, string? prefix)
    {
        var target = prefix is null ? endpoints : endpoints.MapGroup(prefix);

        target.MapGet("/services/config", (
            HttpContext context,
            IOptions<ApolloOptions> options,
            INodeIdentity nodeIdentity) =>
        {
            var environment = ResolveEnvironment(context, options.Value);
            var baseUrl = options.Value.HomepageUrl
                          ?? $"{context.Request.Scheme}://{context.Request.Host}";

            return Results.Json(new[]
            {
                new
                {
                    appName = options.Value.ServiceName,
                    instanceId = nodeIdentity.NodeId,
                    homepageUrl = $"{baseUrl.TrimEnd('/')}/apollo/{environment}"
                }
            });
        });

        target.MapGet("/configs/{appId}/{cluster}/{namespace}", async (
            HttpContext context,
            string appId,
            string cluster,
            string @namespace,
            ApolloConfigQueryService query,
            IOptions<ApolloOptions> options,
            CancellationToken cancellationToken) =>
        {
            var environment = ResolveEnvironment(context, options.Value);
            var clientIp = ResolveClientIp(context);
            var label = context.Request.Query["label"].FirstOrDefault();
            var dataCenter = context.Request.Query["dataCenter"].FirstOrDefault();
            var releaseKey = context.Request.Query["releaseKey"].FirstOrDefault();

            using var activity = SiNanActivities.StartServer("apollo.config.get")
                .Tag("apollo.app_id", appId)
                .Tag("apollo.cluster", cluster)
                .Tag("apollo.namespace", @namespace)
                .Tag("apollo.environment", environment);

            SiNanMetrics.ConfigFetchCount.Add(1);

            var result = await query.LoadAsync(
                appId,
                environment,
                cluster,
                @namespace,
                dataCenter,
                clientIp,
                label,
                cancellationToken);

            if (!result.Found)
            {
                activity.Outcome(false, "namespace not found");
                return Results.NotFound();
            }

            if (!string.IsNullOrEmpty(releaseKey)
                && string.Equals(releaseKey, result.ReleaseKey, StringComparison.Ordinal))
            {
                activity.Outcome(true).Tag("apollo.not_modified", true);
                return Results.StatusCode(StatusCodes.Status304NotModified);
            }

            activity.Outcome(true).Tag("apollo.release_key", result.ReleaseKey);

            return Results.Json(new
            {
                appId = result.AppId,
                cluster = result.Cluster,
                namespaceName = result.NamespaceName,
                configurations = result.Configurations,
                releaseKey = result.ReleaseKey
            });
        });

        target.MapGet("/notifications/v2", async (
            HttpContext context,
            ApolloConfigQueryService query,
            IConfigChangeNotifier notifier,
            ApolloLongPollingLimiter limiter,
            IOptions<ApolloOptions> options,
            IServiceScopeFactory scopeFactory,
            CancellationToken cancellationToken) =>
        {
            if (!limiter.TryAcquire())
            {
                SiNanMetrics.ConnectionLimitRejectedCount.Add(1);
                return Results.StatusCode(StatusCodes.Status429TooManyRequests);
            }

            var queryString = context.Request.Query;
            var appId = queryString["appId"].FirstOrDefault();
            var cluster = queryString["cluster"].FirstOrDefault();
            var notificationsRaw = queryString["notifications"].FirstOrDefault();

            using var activity = SiNanActivities.StartServer("apollo.long_poll")
                .Tag("apollo.app_id", appId)
                .Tag("apollo.cluster", cluster);

            SiNanMetrics.LongPollingActiveCount.Add(1);

            try
            {
            if (string.IsNullOrWhiteSpace(appId)
                || string.IsNullOrWhiteSpace(cluster)
                || string.IsNullOrWhiteSpace(notificationsRaw))
            {
                activity.Outcome(false, "appId, cluster and notifications are required");
                return Results.BadRequest(new { message = "appId, cluster and notifications are required" });
            }

            List<ApolloNotificationRequest>? requested;
            try
            {
                requested = JsonSerializer.Deserialize<List<ApolloNotificationRequest>>(notificationsRaw, Json);
            }
            catch (JsonException)
            {
                return Results.BadRequest(new { message = "invalid notifications format" });
            }

            if (requested is null || requested.Count == 0)
            {
                return Results.BadRequest(new { message = "invalid notifications format" });
            }

            var deduplicated = new Dictionary<string, (string Original, long Id)>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in requested)
            {
                if (string.IsNullOrWhiteSpace(item.NamespaceName))
                {
                    continue;
                }

                var normalized = ApolloKeys.NormalizeNamespace(item.NamespaceName);
                var id = item.NotificationId ?? -1;

                if (!deduplicated.TryGetValue(normalized, out var existing) || id < existing.Id)
                {
                    deduplicated[normalized] = (item.NamespaceName, id);
                }
            }

            if (deduplicated.Count == 0)
            {
                activity.Outcome(false, "no usable namespace in notifications");
                return Results.BadRequest(new { message = "invalid notifications format" });
            }

            var environment = ResolveEnvironment(context, options.Value);
            var dataCenter = queryString["dataCenter"].FirstOrDefault();
            var namespaces = deduplicated.Keys.ToArray();

            var states = await query.GetNotificationStateAsync(
                appId,
                environment,
                cluster,
                namespaces,
                dataCenter,
                cancellationToken);

            var changed = SelectChanged(states, deduplicated);
            if (changed.Count > 0)
            {
                activity.Outcome(true).Tag("apollo.changed", true);
                return Results.Json(changed);
            }

            var watchKeys = states.SelectMany(state => state.Keys).Select(key => key.InternalKey).Distinct().ToArray();
            var timeout = TimeSpan.FromSeconds(Math.Clamp(options.Value.LongPollingTimeoutSeconds, 1, 90));

            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(timeout);

            try
            {
                await foreach (var _ in notifier.SubscribeAsync(watchKeys, timeoutSource.Token))
                {
                    // A long poll lives much longer than a normal request. The
                    // request scoped context already tracks the scope entity, so
                    // re-querying through it would keep returning the version seen
                    // when the poll started. A fresh scope observes the commit.
                    using var recheckScope = scopeFactory.CreateScope();
                    var freshQuery = recheckScope.ServiceProvider.GetRequiredService<ApolloConfigQueryService>();

                    states = await freshQuery.GetNotificationStateAsync(
                        appId,
                        environment,
                        cluster,
                        namespaces,
                        dataCenter,
                        cancellationToken);

                    changed = SelectChanged(states, deduplicated);
                    if (changed.Count > 0)
                    {
                        activity.Outcome(true).Tag("apollo.changed", true);
                        return Results.Json(changed);
                    }
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Long polling timeout: report "not modified".
            }

            activity.Outcome(true).Tag("apollo.changed", false);
            return Results.StatusCode(StatusCodes.Status304NotModified);
            }
            finally
            {
                SiNanMetrics.LongPollingActiveCount.Add(-1);
                limiter.Release();
            }
        });

        // Deprecated v1 endpoint: single namespace, hard coded 30s timeout, single object response.
        target.MapGet("/notifications", async (
            HttpContext context,
            ApolloConfigQueryService query,
            IConfigChangeNotifier notifier,
            IOptions<ApolloOptions> options,
            IServiceScopeFactory scopeFactory,
            CancellationToken cancellationToken) =>
        {
            var queryString = context.Request.Query;
            var appId = queryString["appId"].FirstOrDefault();
            var cluster = queryString["cluster"].FirstOrDefault();
            var namespaceName = queryString["namespace"].FirstOrDefault() ?? "application";
            var notificationId = long.TryParse(queryString["notificationId"].FirstOrDefault(), out var parsed)
                ? parsed
                : -1;

            if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(cluster))
            {
                return Results.BadRequest(new { message = "appId and cluster are required" });
            }

            var environment = ResolveEnvironment(context, options.Value);
            var dataCenter = queryString["dataCenter"].FirstOrDefault();
            var namespaces = new[] { ApolloKeys.NormalizeNamespace(namespaceName) };
            var requested = new Dictionary<string, (string Original, long Id)>(StringComparer.OrdinalIgnoreCase)
            {
                [namespaces[0]] = (namespaceName, notificationId)
            };

            var states = await query.GetNotificationStateAsync(appId, environment, cluster, namespaces, dataCenter, cancellationToken);
            var changed = SelectChanged(states, requested);
            if (changed.Count > 0)
            {
                return Results.Json(changed[0]);
            }

            var watchKeys = states.SelectMany(state => state.Keys).Select(key => key.InternalKey).Distinct().ToArray();
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(TimeSpan.FromSeconds(30));

            try
            {
                await foreach (var _ in notifier.SubscribeAsync(watchKeys, timeoutSource.Token))
                {
                    using var recheckScope = scopeFactory.CreateScope();
                    var freshQuery = recheckScope.ServiceProvider.GetRequiredService<ApolloConfigQueryService>();

                    states = await freshQuery.GetNotificationStateAsync(appId, environment, cluster, namespaces, dataCenter, cancellationToken);
                    changed = SelectChanged(states, requested);
                    if (changed.Count > 0)
                    {
                        return Results.Json(changed[0]);
                    }
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Timeout.
            }

            return Results.StatusCode(StatusCodes.Status304NotModified);
        });
    }

    private static List<object> SelectChanged(
        IReadOnlyList<ApolloNamespaceState> states,
        IReadOnlyDictionary<string, (string Original, long Id)> requested)
    {
        var changed = new List<object>();

        foreach (var state in states)
        {
            var normalized = ApolloKeys.NormalizeNamespace(state.NamespaceName);
            if (!requested.TryGetValue(normalized, out var client))
            {
                continue;
            }

            var latest = state.LatestNotificationId;
            if (latest is null || latest <= client.Id)
            {
                continue;
            }

            var details = state.Keys
                .Where(key => key.NotificationId.HasValue)
                .ToDictionary(key => key.ApolloKey, key => key.NotificationId!.Value, StringComparer.Ordinal);

            changed.Add(new
            {
                namespaceName = client.Original,
                notificationId = latest.Value,
                messages = new { details }
            });
        }

        return changed;
    }

    private static string ResolveEnvironment(HttpContext context, ApolloOptions options) =>
        context.Request.RouteValues.TryGetValue("env", out var routeValue) && routeValue?.ToString() is { Length: > 0 } env
            ? env
            : options.DefaultEnvironment;

    private static string? ResolveClientIp(HttpContext context)
    {
        var explicitIp = context.Request.Query["ip"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(explicitIp))
        {
            return explicitIp;
        }

        var forwarded = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            return forwarded.Split(',')[0].Trim();
        }

        return context.Connection.RemoteIpAddress?.ToString();
    }
}
