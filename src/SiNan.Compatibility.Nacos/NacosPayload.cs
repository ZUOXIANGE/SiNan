using System.Text.Json;
using System.Text.Json.Serialization;
using Google.Protobuf;
using SiNan.Compatibility.Nacos.Grpc;

namespace SiNan.Compatibility.Nacos;

internal static class NacosTypes
{
    public const string ConnectionSetupRequest = "ConnectionSetupRequest";
    public const string SetupAckRequest = "SetupAckRequest";
    public const string HealthCheckRequest = "HealthCheckRequest";
    public const string HealthCheckResponse = "HealthCheckResponse";
    public const string ServerCheckRequest = "ServerCheckRequest";
    public const string ServerCheckResponse = "ServerCheckResponse";
    public const string ClientDetectionRequest = "ClientDetectionRequest";
    public const string ClientDetectionResponse = "ClientDetectionResponse";
    public const string PushAckRequest = "PushAckRequest";
    public const string ErrorResponse = "ErrorResponse";

    public const string ConfigQueryRequest = "ConfigQueryRequest";
    public const string ConfigQueryResponse = "ConfigQueryResponse";
    public const string ConfigPublishRequest = "ConfigPublishRequest";
    public const string ConfigPublishResponse = "ConfigPublishResponse";
    public const string ConfigRemoveRequest = "ConfigRemoveRequest";
    public const string ConfigRemoveResponse = "ConfigRemoveResponse";
    public const string ConfigBatchListenRequest = "ConfigBatchListenRequest";
    public const string ConfigChangeBatchListenResponse = "ConfigChangeBatchListenResponse";
    public const string ConfigChangeNotifyRequest = "ConfigChangeNotifyRequest";
    public const string ConfigChangeNotifyResponse = "ConfigChangeNotifyResponse";

    public const string InstanceRequest = "InstanceRequest";
    public const string InstanceResponse = "InstanceResponse";
    public const string BatchInstanceRequest = "BatchInstanceRequest";
    public const string BatchInstanceResponse = "BatchInstanceResponse";
    public const string PersistentInstanceRequest = "PersistentInstanceRequest";
    public const string ServiceQueryRequest = "ServiceQueryRequest";
    public const string QueryServiceResponse = "QueryServiceResponse";
    public const string SubscribeServiceRequest = "SubscribeServiceRequest";
    public const string SubscribeServiceResponse = "SubscribeServiceResponse";
    public const string ServiceListRequest = "ServiceListRequest";
    public const string ServiceListResponse = "ServiceListResponse";
    public const string NotifySubscriberRequest = "NotifySubscriberRequest";
    public const string NotifySubscriberResponse = "NotifySubscriberResponse";
}

internal static class NacosPayloadCodec
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Payload Create(
        string type,
        object body,
        IReadOnlyDictionary<string, string>? headers = null,
        string? clientIp = null)
    {
        var metadata = new Metadata { Type = type };

        if (!string.IsNullOrEmpty(clientIp))
        {
            metadata.ClientIp = clientIp;
        }

        if (headers is not null)
        {
            foreach (var header in headers)
            {
                metadata.Headers.Add(header.Key, header.Value);
            }
        }

        var json = JsonSerializer.SerializeToUtf8Bytes(body, body.GetType(), Json);

        // The body travels as JSON inside Any.value; Nacos leaves type_url empty.
        return new Payload
        {
            Metadata = metadata,
            Body = new Google.Protobuf.WellKnownTypes.Any { Value = ByteString.CopyFrom(json) }
        };
    }

    public static (string Type, JsonElement Body, IReadOnlyDictionary<string, string> Headers) Read(Payload payload)
    {
        var type = payload.Metadata?.Type ?? "Unknown";
        var json = payload.Body?.Value.ToStringUtf8() ?? "{}";

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (payload.Metadata is not null)
        {
            foreach (var header in payload.Metadata.Headers)
            {
                headers[header.Key] = header.Value;
            }
        }

        JsonElement body;
        try
        {
            body = JsonDocument.Parse(json).RootElement.Clone();
        }
        catch (JsonException)
        {
            body = JsonDocument.Parse("{}").RootElement.Clone();
        }

        return (type, body, headers);
    }

    public static T? ReadBody<T>(JsonElement body) => body.Deserialize<T>(Json);
}

internal sealed record NacosRequestBase
{
    [JsonPropertyName("requestId")]
    public string? RequestId { get; init; }
}

internal record NacosResponseBase
{
    [JsonPropertyName("requestId")]
    public string? RequestId { get; init; }

    [JsonPropertyName("resultCode")]
    public int ResultCode { get; init; } = 200;

    [JsonPropertyName("errorCode")]
    public int ErrorCode { get; init; }

    [JsonPropertyName("success")]
    public bool Success { get; init; } = true;

    [JsonPropertyName("message")]
    public string? Message { get; init; }

    public static T Fail<T>(string? requestId, int errorCode, string message)
        where T : NacosResponseBase, new() => new()
    {
        RequestId = requestId,
        ResultCode = 500,
        ErrorCode = errorCode,
        Success = false,
        Message = message
    };

    public static T Ok<T>(string? requestId)
        where T : NacosResponseBase, new() => new() { RequestId = requestId };
}

internal sealed record NacosConnectionSetupRequest(
    string? ClientVersion,
    string? Tenant,
    Dictionary<string, string>? Labels,
    Dictionary<string, bool>? AbilityTable);

internal sealed record NacosConfigQueryRequest(
    string? RequestId,
    string DataId,
    string Group,
    string? Tenant,
    string? Tag);

internal sealed record NacosConfigPublishRequest(
    string? RequestId,
    string DataId,
    string Group,
    string? Tenant,
    string Content,
    string? CasMd5,
    string? Type,
    Dictionary<string, string>? AdditionMap);

internal sealed record NacosConfigRemoveRequest(
    string? RequestId,
    string DataId,
    string Group,
    string? Tenant,
    string? Tag);

internal sealed record NacosConfigListenContext(string DataId, string Group, string? Tenant, string? Md5);

internal sealed record NacosConfigBatchListenRequest(
    string? RequestId,
    bool Listen,
    List<NacosConfigListenContext> ConfigListenContexts);

internal sealed record NacosConfigQueryResponse : NacosResponseBase
{
    [JsonPropertyName("content")]
    public string? Content { get; init; }

    [JsonPropertyName("encryptedDataKey")]
    public string? EncryptedDataKey { get; init; }

    [JsonPropertyName("contentType")]
    public string? ContentType { get; init; }

    [JsonPropertyName("md5")]
    public string? Md5 { get; init; }

    [JsonPropertyName("lastModified")]
    public long LastModified { get; init; }

    [JsonPropertyName("isBeta")]
    public bool IsBeta { get; init; }

    [JsonPropertyName("tag")]
    public string? Tag { get; init; }
}

internal sealed record NacosConfigChangeBatchListenResponse : NacosResponseBase
{
    [JsonPropertyName("changedConfigs")]
    public List<NacosConfigListenContext> ChangedConfigs { get; init; } = [];
}

internal sealed record NacosConfigPublishResponse : NacosResponseBase;

internal sealed record NacosConfigRemoveResponse : NacosResponseBase;

internal sealed record NacosConfigChangeNotifyRequest
{
    [JsonPropertyName("requestId")]
    public string RequestId { get; init; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("module")]
    public string Module { get; init; } = "config";

    [JsonPropertyName("dataId")]
    public string DataId { get; init; } = string.Empty;

    [JsonPropertyName("group")]
    public string Group { get; init; } = string.Empty;

    [JsonPropertyName("tenant")]
    public string? Tenant { get; init; }

    [JsonPropertyName("contentPush")]
    public bool ContentPush { get; init; }

    [JsonPropertyName("content")]
    public string? Content { get; init; }

    [JsonPropertyName("md5")]
    public string? Md5 { get; init; }

    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("lastModified")]
    public long LastModified { get; init; }
}

internal sealed record NacosInstanceDto
{
    [JsonPropertyName("instanceId")]
    public string? InstanceId { get; init; }

    [JsonPropertyName("ip")]
    public string Ip { get; init; } = string.Empty;

    [JsonPropertyName("port")]
    public int Port { get; init; }

    [JsonPropertyName("weight")]
    public double Weight { get; init; } = 1.0;

    [JsonPropertyName("healthy")]
    public bool Healthy { get; init; } = true;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; } = true;

    [JsonPropertyName("ephemeral")]
    public bool Ephemeral { get; init; } = true;

    [JsonPropertyName("clusterName")]
    public string? ClusterName { get; init; }

    [JsonPropertyName("serviceName")]
    public string? ServiceName { get; init; }

    [JsonPropertyName("metadata")]
    public Dictionary<string, string>? Metadata { get; init; }
}

internal sealed record NacosInstanceRequest(
    string? RequestId,
    string? Namespace,
    string ServiceName,
    string GroupName,
    string Type,
    NacosInstanceDto Instance);

internal sealed record NacosBatchInstanceRequest(
    string? RequestId,
    string? Namespace,
    string ServiceName,
    string GroupName,
    string Type,
    List<NacosInstanceDto> Instances);

internal sealed record NacosServiceQueryRequest(
    string? RequestId,
    string? Namespace,
    string ServiceName,
    string GroupName,
    string? Cluster,
    bool HealthyOnly,
    int UdpPort);

internal sealed record NacosSubscribeServiceRequest(
    string? RequestId,
    string? Namespace,
    string ServiceName,
    string GroupName,
    string? Clusters,
    bool Subscribe);

internal sealed record NacosServiceListRequest(
    string? RequestId,
    string? Namespace,
    string? GroupName,
    int PageNo,
    int PageSize,
    string? Selector);

internal sealed record NacosServiceInfo
{
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("groupName")]
    public string? GroupName { get; init; }

    [JsonPropertyName("clusters")]
    public string? Clusters { get; init; }

    [JsonPropertyName("cacheMillis")]
    public long CacheMillis { get; init; } = 1000;

    [JsonPropertyName("lastRefTime")]
    public long LastRefTime { get; init; }

    [JsonPropertyName("checksum")]
    public string Checksum { get; init; } = string.Empty;

    [JsonPropertyName("allIPs")]
    public bool AllIPs { get; init; }

    [JsonPropertyName("reachProtectionThreshold")]
    public bool ReachProtectionThreshold { get; init; }

    [JsonPropertyName("hosts")]
    public List<NacosInstanceDto> Hosts { get; init; } = [];
}

internal sealed record NacosQueryServiceResponse : NacosResponseBase
{
    [JsonPropertyName("serviceInfo")]
    public NacosServiceInfo? ServiceInfo { get; init; }
}

internal sealed record NacosSubscribeServiceResponse : NacosResponseBase
{
    [JsonPropertyName("serviceInfo")]
    public NacosServiceInfo? ServiceInfo { get; init; }
}

internal sealed record NacosServiceListResponse : NacosResponseBase
{
    [JsonPropertyName("count")]
    public int Count { get; init; }

    [JsonPropertyName("serviceNames")]
    public List<string> ServiceNames { get; init; } = [];
}

internal sealed record NacosInstanceResponse : NacosResponseBase
{
    [JsonPropertyName("type")]
    public string? Type { get; init; }
}

internal sealed record NacosServerCheckResponse : NacosResponseBase
{
    [JsonPropertyName("connectionId")]
    public string? ConnectionId { get; init; }
}

internal sealed record NacosNotifySubscriberRequest
{
    [JsonPropertyName("requestId")]
    public string RequestId { get; init; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("module")]
    public string Module { get; init; } = "naming";

    [JsonPropertyName("namespace")]
    public string? Namespace { get; init; }

    [JsonPropertyName("serviceName")]
    public string ServiceName { get; init; } = string.Empty;

    [JsonPropertyName("groupName")]
    public string GroupName { get; init; } = string.Empty;

    [JsonPropertyName("serviceInfo")]
    public NacosServiceInfo? ServiceInfo { get; init; }
}
