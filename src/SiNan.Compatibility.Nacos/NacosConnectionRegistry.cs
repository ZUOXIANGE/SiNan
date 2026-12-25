using System.Collections.Concurrent;
using System.Threading.Channels;
using Grpc.Core;
using Microsoft.Extensions.Options;
using SiNan.Application.Abstractions;
using SiNan.Compatibility.Nacos.Grpc;
using SiNan.Shared.Diagnostics;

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
/// Pushes are written through a bounded channel so a slow client cannot cause
/// unbounded buffering or block the shared event loop (R11 backpressure).
/// </summary>
public sealed class NacosConnection(string connectionId, string transportId, int pushQueueCapacity = 64)
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private Channel<Payload>? _pushQueue;
    private Task? _writerLoop;

    public string ConnectionId { get; } = connectionId;

    /// <summary>Identifier of the underlying HTTP/2 connection.</summary>
    public string TransportId { get; } = transportId;

    public string? Tenant { get; set; }

    /// <summary>
    /// Authenticated principal. Unary calls and the bi-stream of one client can
    /// land on different connections, so pushes are routed by principal.
    /// </summary>
    public Guid? UserId { get; set; }

    public IServerStreamWriter<Payload>? Writer { get; private set; }

    public int PushQueueCapacity { get; } = Math.Max(pushQueueCapacity, 1);

    public ConcurrentDictionary<string, NacosConfigListener> Listeners { get; } = new(StringComparer.Ordinal);

    public ConcurrentDictionary<string, NacosServiceSubscription> Subscriptions { get; } = new(StringComparer.Ordinal);

    public ConcurrentDictionary<string, NacosRegisteredInstance> RegisteredInstances { get; } = new(StringComparer.Ordinal);

    public bool HasWriter => Writer is not null;

    public void AttachWriter(IServerStreamWriter<Payload> writer)
    {
        if (ReferenceEquals(Writer, writer))
        {
            return;
        }

        DetachWriter();

        Writer = writer;
        _pushQueue = Channel.CreateBounded<Payload>(new BoundedChannelOptions(PushQueueCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });

        _writerLoop = Task.Run(DrainAsync);
    }

    public void DetachWriter()
    {
        Writer = null;
        _pushQueue?.Writer.TryComplete();
        _pushQueue = null;
        _writerLoop = null;
    }

    public async Task WriteAsync(Payload payload, CancellationToken cancellationToken)
    {
        var queue = _pushQueue;
        if (queue is null || Writer is null)
        {
            return;
        }

        // Bounded channel with DropOldest: if the client is not draining its
        // stream, older state-carrying pushes are replaced by newer ones.
        if (queue.Reader.Count >= PushQueueCapacity)
        {
            SiNanMetrics.PushDroppedCount.Add(1);
        }

        await queue.Writer.WriteAsync(payload, cancellationToken);
    }

    private async Task DrainAsync()
    {
        var queue = _pushQueue;
        if (queue is null)
        {
            return;
        }

        try
        {
            await foreach (var payload in queue.Reader.ReadAllAsync())
            {
                var writer = Writer;
                if (writer is null)
                {
                    return;
                }

                await _writeLock.WaitAsync();
                try
                {
                    await writer.WriteAsync(payload);
                }
                finally
                {
                    _writeLock.Release();
                }
            }
        }
        catch (Exception)
        {
            // The gRPC stream is closing; the host tears down the connection in
            // its finally block. Drop the drain loop silently.
        }
    }
}

public sealed class NacosConnectionRegistry(IOptions<NacosOptions> options) : ISubscriptionSnapshotProvider
{
    private readonly ConcurrentDictionary<string, NacosConnection> _connections = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private readonly NacosOptions _options = options.Value;

    /// <summary>
    /// Enforces the configured connection cap before creating a new connection
    /// (R11). Existing connections are always allowed to continue.
    /// </summary>
    public bool TryGetOrAdd(
        string connectionId,
        string transportId,
        out NacosConnection? connection,
        out string? rejection)
    {
        if (_connections.TryGetValue(connectionId, out connection))
        {
            rejection = null;
            return true;
        }

        lock (_gate)
        {
            if (_connections.TryGetValue(connectionId, out connection))
            {
                rejection = null;
                return true;
            }

            if (_connections.Count >= Math.Max(_options.MaxConnections, 1))
            {
                connection = null;
                rejection = $"connection limit reached ({_options.MaxConnections})";
                SiNanMetrics.ConnectionLimitRejectedCount.Add(1);
                return false;
            }

            connection = _connections.GetOrAdd(
                connectionId,
                id => new NacosConnection(id, transportId, _options.PushQueueCapacity));
            rejection = null;
            return true;
        }
    }

    public NacosConnection? Remove(string connectionId)
    {
        if (_connections.TryRemove(connectionId, out var connection))
        {
            connection.DetachWriter();
            return connection;
        }

        return null;
    }

    public IReadOnlyList<NacosConnection> All => _connections.Values.ToArray();

    public SubscriptionOverview GetSnapshot()
    {
        var items = All.Select(connection => new SubscriptionSnapshot(
            connection.ConnectionId,
            connection.UserId,
            connection.HasWriter,
            connection.Listeners.Keys.ToArray(),
            connection.Subscriptions.Values
                .Select(subscription => $"{subscription.Namespace}@@{subscription.Group}@@{subscription.ServiceName}")
                .ToArray(),
            connection.RegisteredInstances.Count)).ToArray();

        return new SubscriptionOverview(
            items.Length,
            items.Sum(item => item.ConfigListeners.Count),
            items.Sum(item => item.ServiceSubscriptions.Count),
            items);
    }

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
