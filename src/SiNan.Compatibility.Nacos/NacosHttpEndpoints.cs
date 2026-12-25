using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SiNan.Application.Configuration;
using SiNan.Application.Identity;
using SiNan.Application.Registry;

namespace SiNan.Compatibility.Nacos;

/// <summary>
/// Nacos 3.x HTTP client API: configuration read, instance register/deregister/
/// list and the authentication endpoints. Writes use the client API here; the
/// Nacos admin API is not implemented.
/// </summary>
public static class NacosHttpEndpoints
{
    public static IEndpointRouteBuilder MapNacosHttpEndpoints(this IEndpointRouteBuilder endpoints, NacosOptions options)
    {
        var basePath = "/" + options.ContextPath.Trim('/');
        var group = endpoints.MapGroup(basePath);

        group.MapGet("/v3/client/cs/config", async (
            HttpContext context,
            ConfigService configuration,
            NacosClientAuthenticator authenticator,
            CancellationToken cancellationToken) =>
        {
            if (!authenticator.TryAuthenticate(context.Request, out _))
            {
                return AccessDenied();
            }

            var dataId = context.Request.Query["dataId"].FirstOrDefault();
            var groupName = context.Request.Query["groupName"].FirstOrDefault() ?? "DEFAULT_GROUP";
            var namespaceId = context.Request.Query["namespaceId"].FirstOrDefault();

            if (string.IsNullOrEmpty(dataId))
            {
                return Envelope(400, null, "Required parameter 'dataId' type String is not present");
            }

            var result = await configuration.GetNacosConfigAsync(
                NacosRequestService.NormalizeTenant(namespaceId),
                groupName,
                dataId,
                cancellationToken);

            if (!result.IsSuccess)
            {
                return Envelope(20004, null, "resource not found");
            }

            var view = result.Value;
            return Envelope(
                0,
                new
                {
                    content = view.Content,
                    md5 = view.Md5,
                    contentType = view.ContentType,
                    lastModified = view.LastModified,
                    encryptedDataKey = (string?)null,
                    isBeta = false,
                    tag = (string?)null
                },
                "success");
        });

        group.MapPost("/v3/client/ns/instance", async (
            HttpContext context,
            RegistryService registry,
            NacosClientAuthenticator authenticator,
            CancellationToken cancellationToken) =>
        {
            if (!authenticator.TryAuthenticate(context.Request, out _))
            {
                return AccessDenied();
            }

            var parameters = await ReadInstanceParameters(context, cancellationToken);

            if (parameters.HeartBeat)
            {
                var heartbeat = await registry.HeartbeatAsync(
                    parameters.NamespaceId,
                    parameters.GroupName,
                    parameters.ServiceName,
                    parameters.Ip,
                    parameters.Port,
                    parameters.ClusterName,
                    cancellationToken);

                return heartbeat.IsSuccess
                    ? Envelope(0, "ok", "success")
                    : Envelope(21003, null, "instance not found");
            }

            var result = await registry.RegisterInstanceAsync(
                new RegisterInstanceRequest(
                    parameters.NamespaceId,
                    parameters.GroupName,
                    parameters.ServiceName,
                    parameters.Ip,
                    parameters.Port,
                    parameters.Weight,
                    parameters.Enabled,
                    parameters.Ephemeral,
                    parameters.ClusterName,
                    parameters.Metadata),
                cancellationToken);

            return result.IsSuccess ? Envelope(0, "ok", "success") : Envelope(400, null, result.Error.Message);
        });

        group.MapDelete("/v3/client/ns/instance", async (
            HttpContext context,
            RegistryService registry,
            NacosClientAuthenticator authenticator,
            CancellationToken cancellationToken) =>
        {
            if (!authenticator.TryAuthenticate(context.Request, out _))
            {
                return AccessDenied();
            }

            var parameters = await ReadInstanceParameters(context, cancellationToken);
            var result = await registry.DeregisterInstanceAsync(
                parameters.NamespaceId,
                parameters.GroupName,
                parameters.ServiceName,
                parameters.Ip,
                parameters.Port,
                parameters.ClusterName,
                cancellationToken);

            return result.IsSuccess ? Envelope(0, "ok", "success") : Envelope(404, null, result.Error.Message);
        });

        group.MapGet("/v3/client/ns/instance/list", async (
            HttpContext context,
            RegistryService registry,
            NacosClientAuthenticator authenticator,
            CancellationToken cancellationToken) =>
        {
            if (!authenticator.TryAuthenticate(context.Request, out _))
            {
                return AccessDenied();
            }

            var namespaceId = NacosRequestService.NormalizeTenant(context.Request.Query["namespaceId"].FirstOrDefault());
            var groupName = context.Request.Query["groupName"].FirstOrDefault() ?? "DEFAULT_GROUP";
            var serviceName = context.Request.Query["serviceName"].FirstOrDefault() ?? string.Empty;

            var result = await registry.GetServiceInfoAsync(
                namespaceId,
                groupName,
                serviceName,
                clusters: null,
                healthyOnly: false,
                cancellationToken);

            if (!result.IsSuccess)
            {
                return Envelope(404, null, result.Error.Message);
            }

            var instances = result.Value.Instances
                .Where(instance => instance.Enabled)
                .Select(instance => new
                {
                    instanceId = instance.InstanceId,
                    ip = instance.Ip,
                    port = instance.Port,
                    weight = instance.Weight,
                    healthy = instance.Healthy,
                    enabled = instance.Enabled,
                    ephemeral = instance.Ephemeral,
                    clusterName = instance.ClusterName,
                    serviceName = $"{groupName}@@{serviceName}",
                    metadata = instance.Metadata
                })
                .ToArray();

            return Envelope(0, instances, "success");
        });

        group.MapPost("/v3/auth/user/login", async (
            HttpContext context,
            IdentityService identity,
            CancellationToken cancellationToken) =>
        {
            var form = await context.Request.ReadFormAsync(cancellationToken);
            var username = form["username"].FirstOrDefault() ?? context.Request.Query["username"].FirstOrDefault();
            var password = form["password"].FirstOrDefault() ?? context.Request.Query["password"].FirstOrDefault();

            var result = await identity.LoginAsync(username ?? string.Empty, password ?? string.Empty, cancellationToken);

            if (!result.IsSuccess)
            {
                return Results.Text(
                    "User not found! Please check user exist or password is right!",
                    "text/plain",
                    statusCode: StatusCodes.Status403Forbidden);
            }

            return Results.Json(new
            {
                globalAdmin = result.Value.GlobalAdmin,
                tokenTtl = result.Value.TokenTtl,
                accessToken = result.Value.AccessToken,
                username = result.Value.Username
            });
        });

        group.MapPost("/v3/auth/user/admin", async (
            HttpContext context,
            IdentityService identity,
            CancellationToken cancellationToken) =>
        {
            var form = await context.Request.ReadFormAsync(cancellationToken);
            var password = form["password"].FirstOrDefault() ?? context.Request.Query["password"].FirstOrDefault();
            password = string.IsNullOrWhiteSpace(password)
                ? Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12))
                : password;

            var result = await identity.BootstrapAsync("nacos", password, "nacos", null, cancellationToken);

            return result.IsSuccess
                ? Results.Json(new { code = 0, data = new { username = "nacos", password }, message = "success" })
                : Results.Json(new { code = 409, message = "have admin user cannot use it.", data = (object?)null });
        });

        return endpoints;
    }

    private static IResult Envelope(int code, object? data, string message) =>
        Results.Json(new { code, message, data });

    private static IResult AccessDenied() => Results.Json(
        new { code = 10001, message = "access denied", data = NacosClientAuthenticator.UnauthorizedMessage },
        statusCode: StatusCodes.Status403Forbidden);

    private sealed record InstanceParameters(
        string NamespaceId,
        string GroupName,
        string ServiceName,
        string Ip,
        int Port,
        double Weight,
        bool Enabled,
        bool Ephemeral,
        string ClusterName,
        IReadOnlyDictionary<string, string> Metadata,
        bool HeartBeat);

    private static async Task<InstanceParameters> ReadInstanceParameters(
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var query = context.Request.Query;
        var form = context.Request.HasFormContentType
            ? await context.Request.ReadFormAsync(cancellationToken)
            : null;

        string? Read(string key) => query[key].FirstOrDefault() ?? form?[key].FirstOrDefault();

        var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
        var rawMetadata = Read("metadata");

        if (!string.IsNullOrWhiteSpace(rawMetadata))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(rawMetadata);
                if (parsed is not null)
                {
                    foreach (var pair in parsed)
                    {
                        metadata[pair.Key] = pair.Value;
                    }
                }
            }
            catch (JsonException)
            {
                // Ignore malformed metadata, matching the tolerant client behaviour.
            }
        }

        // RedNb.Nacos sends heartbeats as form encoded "beat=true", while raw
        // Nacos 3.3 HTTP clients use the "heartBeat=true" query parameter.
        var heartBeat = bool.TryParse(Read("heartBeat"), out var heartBeatQuery) && heartBeatQuery
                        || bool.TryParse(Read("beat"), out var beatForm) && beatForm;

        return new InstanceParameters(
            NacosRequestService.NormalizeTenant(Read("namespaceId")),
            Read("groupName") ?? "DEFAULT_GROUP",
            Read("serviceName") ?? string.Empty,
            Read("ip") ?? string.Empty,
            int.TryParse(Read("port"), out var port) ? port : 0,
            double.TryParse(Read("weight"), out var weight) ? weight : 1.0,
            !bool.TryParse(Read("enabled"), out var enabled) || enabled,
            !bool.TryParse(Read("ephemeral"), out var ephemeral) || ephemeral,
            Read("clusterName") ?? "DEFAULT",
            metadata,
            heartBeat);
    }
}
