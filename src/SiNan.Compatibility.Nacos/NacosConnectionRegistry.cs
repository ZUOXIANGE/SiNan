using System.Collections.Concurrent;
using Grpc.Core;
using SiNan.Compatibility.Nacos.Grpc;

namespace SiNan.Compatibility.Nacos;

/// <summary>
/// A configuration listener registered by a client. <see cref="NotificationKey"/>
/// is the domain notification key used to route changes, while
/// <see cref="RawTenant"/> is echoed back unchanged: Nacos clients key their local
/// cache by the tenant exactly as they sent it, so an empty tenant and
/// <c>public</c> are different cache keys on the client.
/// </summary>
public sealed record NacosConfigListener(
    string Key,
    string NotificationKey,
    string DataId,
    string Group,
    string Tenant,
    string? RawTenant);

public sealed record NacosServiceSubscription(
    string Key,
    string ServiceKey,
    string Namespace,
    string? RawNamespace,
    string Group,
    string ServiceName,
    string? RawClusters);

public sealed record NacosRegisteredInstance(
    string Namespace,
    string Group,
    string ServiceName,
    string Ip,
    int Port,
    string Cluster);

/// <summary>
/// State of one gRPC client connection: the bi-stream writer, registered config
/// listeners, service subscriptions and ephemeral instances registered by it.
/// </summary>
public sealed class NacosConnection(string connectionId, string transportId)
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public string ConnectionId { get; } = connectionId;

    /// <summary>Identifier of the underlying HTTP/2 connection.</summary>
    public string TransportId { get; } = transportId;

    public string? Tenant { get; set; }

    /// <summary>
    /// Authenticated principal. Unary calls and the bi-stream of one client can
    /// land on different connections, so pushes are routed by principal.
    /// </summary>
    public Guid? UserId { get; set; }

    public IServerStreamWriter<Payload>? Writer { get; set; }

    public ConcurrentDictionary<string, NacosConfigListener> Listeners { get; } = new(StringComparer.Ordinal);

    public ConcurrentDictionary<string, NacosServiceSubscription> Subscriptions { get; } = new(StringComparer.Ordinal);

    public ConcurrentDictionary<string, NacosRegisteredInstance> RegisteredInstances { get; } = new(StringComparer.Ordinal);

    public async Task WriteAsync(Payload payload, CancellationToken cancellationToken)
    {
        if (Writer is null)
        {
            return;
        }

        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            await Writer.WriteAsync(payload, cancellationToken);
        }
        finally
        {
            _writeLock.Release();
        }
    }
}

public sealed class NacosConnectionRegistry
{
    private readonly ConcurrentDictionary<string, NacosConnection> _connections = new(StringComparer.Ordinal);

    public NacosConnection GetOrAdd(string connectionId, string transportId) =>
        _connections.GetOrAdd(connectionId, id => new NacosConnection(id, transportId));

    public NacosConnection? Remove(string connectionId) =>
        _connections.TryRemove(connectionId, out var connection) ? connection : null;

    public IReadOnlyList<NacosConnection> All => _connections.Values.ToArray();

    /// <summary>
    /// Resolves the connection a payload belongs to. Nacos clients echo the
    /// connection id assigned by <c>ServerCheck</c> in the payload headers of every
    /// later request, including the bi-stream setup, so the id is stable even when
    /// unary calls and the bi-stream land on different HTTP/2 connections. Payloads
    /// without the header fall back to the transport id.
    /// </summary>
    public static string ResolveConnectionId(IReadOnlyDictionary<string, string> headers, string transportId) =>
        headers.TryGetValue("connectionId", out var connectionId) && !string.IsNullOrWhiteSpace(connectionId)
            ? connectionId
            : transportId;
}
