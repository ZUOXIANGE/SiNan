using Grpc.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Json;
using SiNan.Application.Configuration;
using SiNan.Application.Registry;
using SiNan.Compatibility.Nacos.Grpc;
using SiNan.Shared.Diagnostics;

namespace SiNan.Compatibility.Nacos;

/// <summary>
/// Unary Nacos request service. Every business request travels over
/// <c>Request/request</c>; the payload type selects the handler and the body is
/// JSON (see docs/research/nacos-grpc-protocol.md).
/// </summary>
public sealed class NacosRequestService(
    ConfigService configuration,
    RegistryService registry,
    NacosConnectionRegistry connections,
    NacosClientAuthenticator authenticator,
    IOptions<NacosOptions> options) : Request.RequestBase
{
    public override async Task<Payload> request(Payload payload, ServerCallContext context)
    {
        var (type, _, _) = NacosPayloadCodec.Read(payload);

        using var activity = SiNanActivities.StartServer("nacos.request")
            .Tag("nacos.type", type)
            .Tag("rpc.system", "grpc")
            .Tag("rpc.service", "Request")
            .Tag("rpc.method", "request");

        var response = await HandleAsync(payload, context);

        var failed = response.Metadata?.Type == NacosTypes.ErrorResponse;
        activity.Outcome(!failed, failed ? "the server returned an error response" : null);

        return response;
    }

    private async Task<Payload> HandleAsync(Payload payload, ServerCallContext context)
    {
        var (type, body, headers) = NacosPayloadCodec.Read(payload);
        var cancellationToken = context.CancellationToken;

        if (!authenticator.TryAuthenticate(headers, out var principal))
        {
            return NacosPayloadCodec.Create(
                NacosTypes.ErrorResponse,
                NacosResponseBase.Fail<NacosResponseBase>(null, 403, NacosClientAuthenticator.UnauthorizedMessage));
        }

        var transportId = context.GetHttpContext().Connection.Id;

        // ServerCheck assigns the connection id the client echoes in the headers of
        // every later payload, which is what correlates unary calls with the
        // bi-stream that carries the server pushes.
        if (type == NacosTypes.ServerCheckRequest)
        {
            return NacosPayloadCodec.Create(
                NacosTypes.ServerCheckResponse,
                new NacosServerCheckResponse
                {
                    RequestId = ReadRequestId(body),
                    ConnectionId = Guid.NewGuid().ToString("N")
                });
        }

        if (!connections.TryGetOrAdd(
                NacosConnectionRegistry.ResolveConnectionId(headers, transportId),
                transportId,
                out var connection,
                out var rejection))
        {
            return NacosPayloadCodec.Create(
                NacosTypes.ErrorResponse,
                NacosResponseBase.Fail<NacosResponseBase>(null, 429, rejection ?? "connection limit reached"));
        }

        connection!.UserId = principal?.UserId;

        return type switch
        {
            NacosTypes.ConfigQueryRequest => await HandleConfigQueryAsync(body, cancellationToken),
            NacosTypes.ConfigPublishRequest => await HandleConfigPublishAsync(body, cancellationToken),
            NacosTypes.ConfigRemoveRequest => await HandleConfigRemoveAsync(body, cancellationToken),
            NacosTypes.ConfigBatchListenRequest => await HandleConfigListenAsync(body, connection, cancellationToken),
            NacosTypes.InstanceRequest or NacosTypes.PersistentInstanceRequest => await HandleInstanceAsync(body, connection, cancellationToken),
            NacosTypes.BatchInstanceRequest => await HandleBatchInstanceAsync(body, connection, cancellationToken),
            NacosTypes.ServiceQueryRequest => await HandleServiceQueryAsync(body, cancellationToken),
            NacosTypes.SubscribeServiceRequest => await HandleSubscribeAsync(body, connection, cancellationToken),
            NacosTypes.ServiceListRequest => await HandleServiceListAsync(body, cancellationToken),
            NacosTypes.HealthCheckRequest => NacosPayloadCodec.Create(
                NacosTypes.HealthCheckResponse,
                NacosResponseBase.Ok<NacosResponseBase>(ReadRequestId(body))),
            _ => NacosPayloadCodec.Create(
                NacosTypes.ErrorResponse,
                NacosResponseBase.Fail<NacosResponseBase>(ReadRequestId(body), 400, $"unsupported request type {type}"))
        };
    }

    private async Task<Payload> HandleConfigQueryAsync(JsonElement body, CancellationToken cancellationToken)
    {
        var request = NacosPayloadCodec.ReadBody<NacosConfigQueryRequest>(body);
        if (request is null)
        {
            return NacosPayloadCodec.Create(
                NacosTypes.ConfigQueryResponse,
                NacosResponseBase.Fail<NacosConfigQueryResponse>(null, 400, "invalid request"));
        }

        var result = await configuration.GetNacosConfigAsync(
            NormalizeTenant(request.Tenant),
            request.Group,
            request.DataId,
            cancellationToken);

        if (!result.IsSuccess)
        {
            return NacosPayloadCodec.Create(
                NacosTypes.ConfigQueryResponse,
                NacosResponseBase.Fail<NacosConfigQueryResponse>(request.RequestId, 300, "config data not exist"));
        }

        var view = result.Value;
        return NacosPayloadCodec.Create(
            NacosTypes.ConfigQueryResponse,
            new NacosConfigQueryResponse
            {
                RequestId = request.RequestId,
                Content = view.Content,
                Md5 = view.Md5,
                ContentType = view.ContentType,
                LastModified = view.LastModified,
                Tag = request.Tag
            });
    }

    private async Task<Payload> HandleConfigPublishAsync(JsonElement body, CancellationToken cancellationToken)
    {
        var request = NacosPayloadCodec.ReadBody<NacosConfigPublishRequest>(body);
        if (request is null)
        {
            return NacosPayloadCodec.Create(
                NacosTypes.ConfigPublishResponse,
                NacosResponseBase.Fail<NacosConfigPublishResponse>(null, 400, "invalid request"));
        }

        var result = await configuration.PublishNacosConfigAsync(
            NormalizeTenant(request.Tenant),
            request.Group,
            request.DataId,
            request.Content,
            request.Type,
            "nacos-client",
            cancellationToken);

        return NacosPayloadCodec.Create(
            NacosTypes.ConfigPublishResponse,
            result.IsSuccess
                ? NacosResponseBase.Ok<NacosConfigPublishResponse>(request.RequestId)
                : NacosResponseBase.Fail<NacosConfigPublishResponse>(request.RequestId, 500, result.Error.Message));
    }

    private async Task<Payload> HandleConfigRemoveAsync(JsonElement body, CancellationToken cancellationToken)
    {
        var request = NacosPayloadCodec.ReadBody<NacosConfigRemoveRequest>(body);
        if (request is null)
        {
            return NacosPayloadCodec.Create(
                NacosTypes.ConfigRemoveResponse,
                NacosResponseBase.Fail<NacosResponseBase>(null, 400, "invalid request"));
        }

        var result = await configuration.RemoveNacosConfigAsync(
            NormalizeTenant(request.Tenant),
            request.Group,
            request.DataId,
            cancellationToken);

        return NacosPayloadCodec.Create(
            NacosTypes.ConfigRemoveResponse,
            result.IsSuccess
                ? NacosResponseBase.Ok<NacosConfigRemoveResponse>(request.RequestId)
                : NacosResponseBase.Fail<NacosConfigRemoveResponse>(request.RequestId, 300, "config data not exist"));
    }

    private async Task<Payload> HandleConfigListenAsync(
        JsonElement body,
        NacosConnection connection,
        CancellationToken cancellationToken)
    {
        var request = NacosPayloadCodec.ReadBody<NacosConfigBatchListenRequest>(body);
        if (request is null)
        {
            return NacosPayloadCodec.Create(
                NacosTypes.ConfigChangeBatchListenResponse,
                NacosResponseBase.Fail<NacosResponseBase>(null, 400, "invalid request"));
        }

        var changed = new List<NacosConfigListenContext>();

        if (request.Listen)
        {
            var prospective = new HashSet<string>(StringComparer.Ordinal);
            foreach (var listenContext in request.ConfigListenContexts)
            {
                var tenant = NormalizeTenant(listenContext.Tenant);
                var notificationKey = $"{listenContext.DataId}+{listenContext.Group}+{tenant}";
                prospective.Add($"{notificationKey}@@{listenContext.Tenant}");
            }

            var additional = prospective.Count(key => !connection.Listeners.ContainsKey(key));
            if (connection.Listeners.Count + additional > Math.Max(options.Value.MaxListenersPerConnection, 1))
            {
                SiNanMetrics.ConnectionLimitRejectedCount.Add(1);
                return NacosPayloadCodec.Create(
                    NacosTypes.ErrorResponse,
                    NacosResponseBase.Fail<NacosResponseBase>(
                        request.RequestId,
                        429,
                        $"listener limit reached ({options.Value.MaxListenersPerConnection})"));
            }
        }

        foreach (var listenContext in request.ConfigListenContexts)
        {
            var tenant = NormalizeTenant(listenContext.Tenant);
            var notificationKey = $"{listenContext.DataId}+{listenContext.Group}+{tenant}";
            var key = $"{notificationKey}@@{listenContext.Tenant}";

            if (!request.Listen)
            {
                connection.Listeners.TryRemove(key, out _);
                continue;
            }

            connection.Listeners[key] = new NacosConfigListener(
                key,
                notificationKey,
                listenContext.DataId,
                listenContext.Group,
                tenant,
                listenContext.Tenant);

            var current = await configuration.GetNacosConfigAsync(
                tenant,
                listenContext.Group,
                listenContext.DataId,
                cancellationToken);

            if (current.IsSuccess && !string.Equals(current.Value.Md5, listenContext.Md5, StringComparison.Ordinal))
            {
                // Echo the context unchanged: the client resolves its cache entry with
                // the tenant exactly as it sent it.
                changed.Add(listenContext);
            }
        }

        return NacosPayloadCodec.Create(
            NacosTypes.ConfigChangeBatchListenResponse,
            new NacosConfigChangeBatchListenResponse { RequestId = request.RequestId, ChangedConfigs = changed });
    }

    private async Task<Payload> HandleInstanceAsync(
        JsonElement body,
        NacosConnection connection,
        CancellationToken cancellationToken)
    {
        var request = NacosPayloadCodec.ReadBody<NacosInstanceRequest>(body);
        if (request?.Instance is null)
        {
            return NacosPayloadCodec.Create(
                NacosTypes.InstanceResponse,
                NacosResponseBase.Fail<NacosInstanceResponse>(null, 400, "invalid request"));
        }

        var namespaceId = NormalizeTenant(request.Namespace);
        var cluster = string.IsNullOrWhiteSpace(request.Instance.ClusterName) ? "DEFAULT" : request.Instance.ClusterName;

        if (string.Equals(request.Type, "deregisterInstance", StringComparison.Ordinal))
        {
            var result = await registry.DeregisterInstanceAsync(
                namespaceId,
                request.GroupName,
                request.ServiceName,
                request.Instance.Ip,
                request.Instance.Port,
                cluster,
                cancellationToken);

            connection.RegisteredInstances.TryRemove(
                BuildInstanceKey(namespaceId, request.GroupName, request.ServiceName, request.Instance.Ip, request.Instance.Port, cluster),
                out _);

            return NacosPayloadCodec.Create(
                NacosTypes.InstanceResponse,
                result.IsSuccess
                    ? new NacosInstanceResponse { RequestId = request.RequestId, Type = request.Type }
                    : NacosResponseBase.Fail<NacosInstanceResponse>(request.RequestId, 404, result.Error.Message));
        }

        var register = await RegisterAsync(namespaceId, request.GroupName, request.ServiceName, request.Instance, cluster, cancellationToken);

        var instanceKey = BuildInstanceKey(
            namespaceId,
            request.GroupName,
            request.ServiceName,
            request.Instance.Ip,
            request.Instance.Port,
            cluster);

        if (register.IsSuccess && request.Instance.Ephemeral
            && !connection.RegisteredInstances.ContainsKey(instanceKey)
            && connection.RegisteredInstances.Count >= Math.Max(options.Value.MaxRegisteredInstancesPerConnection, 1))
        {
            SiNanMetrics.ConnectionLimitRejectedCount.Add(1);
            return NacosPayloadCodec.Create(
                NacosTypes.ErrorResponse,
                NacosResponseBase.Fail<NacosResponseBase>(
                    request.RequestId,
                    429,
                    $"registered instance limit reached ({options.Value.MaxRegisteredInstancesPerConnection})"));
        }

        if (register.IsSuccess && request.Instance.Ephemeral)
        {
            connection.RegisteredInstances[instanceKey] = new NacosRegisteredInstance(
                namespaceId,
                request.GroupName,
                request.ServiceName,
                request.Instance.Ip,
                request.Instance.Port,
                cluster);
        }

        return NacosPayloadCodec.Create(
            NacosTypes.InstanceResponse,
            register.IsSuccess
                ? new NacosInstanceResponse { RequestId = request.RequestId, Type = request.Type }
                : NacosResponseBase.Fail<NacosInstanceResponse>(request.RequestId, 400, register.Error.Message));
    }

    private async Task<Payload> HandleBatchInstanceAsync(
        JsonElement body,
        NacosConnection connection,
        CancellationToken cancellationToken)
    {
        var request = NacosPayloadCodec.ReadBody<NacosBatchInstanceRequest>(body);
        if (request is null)
        {
            return NacosPayloadCodec.Create(
                NacosTypes.BatchInstanceResponse,
                NacosResponseBase.Fail<NacosResponseBase>(null, 400, "invalid request"));
        }

        var namespaceId = NormalizeTenant(request.Namespace);

        foreach (var instance in request.Instances)
        {
            var cluster = string.IsNullOrWhiteSpace(instance.ClusterName) ? "DEFAULT" : instance.ClusterName;

            if (string.Equals(request.Type, "batchDeregisterInstance", StringComparison.Ordinal))
            {
                await registry.DeregisterInstanceAsync(
                    namespaceId,
                    request.GroupName,
                    request.ServiceName,
                    instance.Ip,
                    instance.Port,
                    cluster,
                    cancellationToken);

                continue;
            }

            await RegisterAsync(namespaceId, request.GroupName, request.ServiceName, instance, cluster, cancellationToken);
        }

        return NacosPayloadCodec.Create(
            NacosTypes.BatchInstanceResponse,
            NacosResponseBase.Ok<NacosResponseBase>(request.RequestId));
    }

    private async Task<Payload> HandleServiceQueryAsync(JsonElement body, CancellationToken cancellationToken)
    {
        var request = NacosPayloadCodec.ReadBody<NacosServiceQueryRequest>(body);
        if (request is null)
        {
            return NacosPayloadCodec.Create(
                NacosTypes.QueryServiceResponse,
                NacosResponseBase.Fail<NacosQueryServiceResponse>(null, 400, "invalid request"));
        }

        var clusters = string.IsNullOrWhiteSpace(request.Cluster)
            ? null
            : request.Cluster.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var result = await registry.GetServiceInfoAsync(
            NormalizeTenant(request.Namespace),
            request.GroupName,
            request.ServiceName,
            clusters,
            request.HealthyOnly,
            cancellationToken);

        return NacosPayloadCodec.Create(
            NacosTypes.QueryServiceResponse,
            result.IsSuccess
                ? new NacosQueryServiceResponse { RequestId = request.RequestId, ServiceInfo = Map(result.Value, request.Cluster) }
                : NacosResponseBase.Fail<NacosQueryServiceResponse>(request.RequestId, 404, result.Error.Message));
    }

    private async Task<Payload> HandleSubscribeAsync(
        JsonElement body,
        NacosConnection connection,
        CancellationToken cancellationToken)
    {
        var request = NacosPayloadCodec.ReadBody<NacosSubscribeServiceRequest>(body);
        if (request is null)
        {
            return NacosPayloadCodec.Create(
                NacosTypes.SubscribeServiceResponse,
                NacosResponseBase.Fail<NacosSubscribeServiceResponse>(null, 400, "invalid request"));
        }

        var namespaceId = NormalizeTenant(request.Namespace);
        var serviceKey = $"{namespaceId}@@{request.GroupName}@@{request.ServiceName}";
        var key = $"{serviceKey}@@{request.Clusters}";

        if (request.Subscribe && !connection.Subscriptions.ContainsKey(key)
            && connection.Subscriptions.Count >= Math.Max(options.Value.MaxSubscriptionsPerConnection, 1))
        {
            SiNanMetrics.ConnectionLimitRejectedCount.Add(1);
            return NacosPayloadCodec.Create(
                NacosTypes.ErrorResponse,
                NacosResponseBase.Fail<NacosResponseBase>(
                    request.RequestId,
                    429,
                    $"subscription limit reached ({options.Value.MaxSubscriptionsPerConnection})"));
        }

        if (request.Subscribe)
        {
            var added = connection.Subscriptions.TryAdd(
                key,
                new NacosServiceSubscription(
                    key,
                    serviceKey,
                    namespaceId,
                    request.Namespace,
                    request.GroupName,
                    request.ServiceName,
                    request.Clusters));

            if (added)
            {
                SiNanMetrics.SubscriptionActiveCount.Add(1);
            }
        }
        else
        {
            if (connection.Subscriptions.TryRemove(key, out _))
            {
                SiNanMetrics.SubscriptionActiveCount.Add(-1);
            }
        }

        var clusters = string.IsNullOrWhiteSpace(request.Clusters)
            ? null
            : request.Clusters.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var info = await registry.GetServiceInfoAsync(
            namespaceId,
            request.GroupName,
            request.ServiceName,
            clusters,
            healthyOnly: false,
            cancellationToken);

        return NacosPayloadCodec.Create(
            NacosTypes.SubscribeServiceResponse,
            info.IsSuccess
                ? new NacosSubscribeServiceResponse { RequestId = request.RequestId, ServiceInfo = Map(info.Value, request.Clusters) }
                : new NacosSubscribeServiceResponse { RequestId = request.RequestId, ServiceInfo = EmptyServiceInfo(request) });
    }

    private async Task<Payload> HandleServiceListAsync(JsonElement body, CancellationToken cancellationToken)
    {
        var request = NacosPayloadCodec.ReadBody<NacosServiceListRequest>(body);
        var services = await registry.ListServicesAsync(request?.Namespace, cancellationToken);

        var names = services
            .Where(service => request?.GroupName is null || service.GroupName == request.GroupName)
            .Select(service => service.ServiceName)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return NacosPayloadCodec.Create(
            NacosTypes.ServiceListResponse,
            new NacosServiceListResponse
            {
                RequestId = request?.RequestId,
                Count = names.Count,
                ServiceNames = names
            });
    }

    private async Task<Shared.Results.Result<InstanceSummary>> RegisterAsync(
        string namespaceId,
        string groupName,
        string serviceName,
        NacosInstanceDto instance,
        string cluster,
        CancellationToken cancellationToken) =>
        await registry.RegisterInstanceAsync(
            new RegisterInstanceRequest(
                namespaceId,
                groupName,
                serviceName,
                instance.Ip,
                instance.Port,
                instance.Weight,
                instance.Enabled,
                instance.Ephemeral,
                cluster,
                instance.Metadata ?? new Dictionary<string, string>()),
            cancellationToken);

    /// <summary>
    /// Maps a service view to the Nacos wire shape. <paramref name="clusters"/> is
    /// echoed from the request: Nacos clients derive their subscription key from the
    /// cluster string they asked for, so a push that reports the union of the
    /// instance clusters would never match the registered callback.
    /// </summary>
    internal static NacosServiceInfo Map(ServiceInfoView info, string? clusters) => new()
    {
        Name = info.ServiceName,
        GroupName = info.GroupName,
        Clusters = clusters,
        LastRefTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        ReachProtectionThreshold = info.ProtectionTriggered,
        Hosts = info.Instances
            .Select(instance => new NacosInstanceDto
            {
                InstanceId = instance.InstanceId,
                Ip = instance.Ip,
                Port = instance.Port,
                Weight = instance.Weight,
                Healthy = instance.Healthy,
                Enabled = instance.Enabled,
                Ephemeral = instance.Ephemeral,
                ClusterName = instance.ClusterName,
                ServiceName = $"{info.GroupName}@@{info.ServiceName}",
                Metadata = new Dictionary<string, string>(instance.Metadata)
            })
            .ToList()
    };

    private static NacosServiceInfo EmptyServiceInfo(NacosSubscribeServiceRequest request) => new()
    {
        Name = request.ServiceName,
        GroupName = request.GroupName,
        Clusters = request.Clusters
    };

    private static string BuildInstanceKey(
        string namespaceId,
        string group,
        string serviceName,
        string ip,
        int port,
        string cluster) => $"{namespaceId}@@{group}@@{serviceName}|{ip}|{port}|{cluster}";

    internal static string NormalizeTenant(string? tenant) =>
        SiNan.Compatibility.CompatibilityConventions.NormalizeTenant(tenant);

    private static string? ReadRequestId(JsonElement body) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty("requestId", out var requestId)
            ? requestId.GetString()
            : null;
}

/// <summary>
/// Bi-directional stream service. It carries the connection setup (answered with
/// a <c>SetupAckRequest</c> push), client acknowledgements for server pushes and
/// the lifecycle of the connection state.
/// </summary>
public sealed class NacosBiStreamService(
    NacosConnectionRegistry connections,
    NacosClientAuthenticator authenticator,
    IServiceScopeFactory scopeFactory,
    ILogger<NacosBiStreamService> logger) : BiRequestStream.BiRequestStreamBase
{
    public override async Task requestBiStream(
        IAsyncStreamReader<Payload> requestStream,
        IServerStreamWriter<Payload> responseStream,
        ServerCallContext context)
    {
        var transportId = context.GetHttpContext().Connection.Id;
        NacosConnection? connection = null;

        try
        {
            await foreach (var payload in requestStream.ReadAllAsync(context.CancellationToken))
            {
                var (type, body, headers) = NacosPayloadCodec.Read(payload);

                // The setup payload carries the connection id assigned by ServerCheck,
                // which is what ties this stream to the unary calls of the same client.
                if (connection is null)
                {
                    if (!connections.TryGetOrAdd(
                            NacosConnectionRegistry.ResolveConnectionId(headers, transportId),
                            transportId,
                            out connection,
                            out var rejection))
                    {
                        await responseStream.WriteAsync(NacosPayloadCodec.Create(
                            NacosTypes.ErrorResponse,
                            NacosResponseBase.Fail<NacosResponseBase>(null, 429, rejection ?? "connection limit reached")));
                        return;
                    }
                }

                connection!.AttachWriter(responseStream);

                switch (type)
                {
                    case NacosTypes.ConnectionSetupRequest:
                    {
                        using var setupActivity = SiNanActivities.StartServer("nacos.connection.setup")
                            .Tag("nacos.type", type);

                        if (!authenticator.TryAuthenticate(headers, out var principal))
                        {
                            setupActivity.Outcome(false, "unauthenticated");
                            await connection.WriteAsync(
                                NacosPayloadCodec.Create(
                                    NacosTypes.ErrorResponse,
                                    NacosResponseBase.Fail<NacosResponseBase>(null, 403, NacosClientAuthenticator.UnauthorizedMessage)),
                                context.CancellationToken);
                            return;
                        }

                        connection.UserId = principal?.UserId;

                        var setup = NacosPayloadCodec.ReadBody<NacosConnectionSetupRequest>(body);
                        connection.Tenant = setup?.Tenant;

                        await connection.WriteAsync(
                            NacosPayloadCodec.Create(
                                NacosTypes.SetupAckRequest,
                                new { requestId = Guid.NewGuid().ToString("N") }),
                            context.CancellationToken);

                        setupActivity.Outcome(true);
                        break;
                    }

                    case NacosTypes.HealthCheckRequest:
                        await connection.WriteAsync(
                            NacosPayloadCodec.Create(
                                NacosTypes.HealthCheckResponse,
                                NacosResponseBase.Ok<NacosResponseBase>(null)),
                            context.CancellationToken);
                        break;

                    default:
                        // Client acknowledgements for server pushes require no action.
                        logger.LogDebug("Received {Type} on the bi-stream of connection {ConnectionId}.", type, connection.ConnectionId);
                        break;
                }
            }
        }
        finally
        {
            if (connection is not null)
            {
                connections.Remove(connection.ConnectionId);
                await CleanupAsync(connection, context.CancellationToken);
            }
        }
    }

    private async Task CleanupAsync(NacosConnection connection, CancellationToken cancellationToken)
    {
        if (connection.RegisteredInstances.IsEmpty)
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<RegistryService>();

        foreach (var instance in connection.RegisteredInstances.Values)
        {
            try
            {
                await registry.DeregisterInstanceAsync(
                    instance.Namespace,
                    instance.Group,
                    instance.ServiceName,
                    instance.Ip,
                    instance.Port,
                    instance.Cluster,
                    cancellationToken);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Failed to deregister an instance of a closed connection.");
            }
        }
    }
}
