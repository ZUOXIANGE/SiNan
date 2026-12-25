using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using Npgsql;

namespace SiNan.LoadTests;

public sealed record EnvironmentSnapshot(
    double CpuPercent,
    long WorkingSetMb,
    long PrivateMemoryMb,
    double AllocatedMb,
    long Gen0Collections,
    long Gen1Collections,
    long Gen2Collections,
    int DatabaseConnections,
    double RedisOpsPerSecond,
    long RedisTotalCommands);

public sealed record EnvironmentSummary(
    double PeakCpuPercent,
    double AvgCpuPercent,
    long PeakWorkingSetMb,
    long PeakPrivateMemoryMb,
    double AllocatedMb,
    long Gen0Collections,
    long Gen1Collections,
    long Gen2Collections,
    int PeakDatabaseConnections,
    double PeakRedisOpsPerSecond,
    long RedisCommandsDelta)
{
    public string ToMarkdownRow() =>
        $"| {PeakCpuPercent:F1}% / {AvgCpuPercent:F1}% | {PeakWorkingSetMb} / {PeakPrivateMemoryMb} | {AllocatedMb:F0} | {Gen0Collections} / {Gen1Collections} / {Gen2Collections} | {PeakDatabaseConnections} | {PeakRedisOpsPerSecond:F0} | {RedisCommandsDelta} |";
}

/// <summary>
/// Samples real CPU/memory/GC counters of the tested process plus database and
/// Redis counters. The host and the load generators share one process, so these
/// are conservative upper bounds for the server alone.
/// </summary>
public sealed class MetricsSampler : IAsyncDisposable
{
    private readonly string _postgres;
    private readonly string _redisHost;
    private readonly int _redisPort;
    private readonly Process _process = Process.GetCurrentProcess();
    private readonly CancellationTokenSource _cts = new();
    private readonly List<EnvironmentSnapshot> _samples = [];
    private readonly Task _loop;

    private TimeSpan _lastCpu = TimeSpan.Zero;
    private DateTime _lastSample = DateTime.UtcNow;
    private long _lastRedisCommands;

    public MetricsSampler(string postgresConnectionString, string redisConnectionString)
    {
        _postgres = postgresConnectionString;
        var endpoint = redisConnectionString.Split(',', StringSplitOptions.RemoveEmptyEntries)[0];
        var parts = endpoint.Split(':');
        _redisHost = parts[0];
        _redisPort = parts.Length > 1 && int.TryParse(parts[1], out var port) ? port : 6379;
        _lastCpu = _process.TotalProcessorTime;
        _lastRedisCommands = ReadRedisStats().TotalCommands;
        _loop = Task.Run(SampleLoopAsync);
    }

    public EnvironmentSummary Summarize()
    {
        lock (_samples)
        {
            if (_samples.Count == 0)
            {
                return new EnvironmentSummary(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            }

            return new EnvironmentSummary(
                _samples.Max(s => s.CpuPercent),
                _samples.Average(s => s.CpuPercent),
                _samples.Max(s => s.WorkingSetMb),
                _samples.Max(s => s.PrivateMemoryMb),
                Math.Max(0, (_samples[^1].AllocatedMb - _samples[0].AllocatedMb)),
                _samples[^1].Gen0Collections - _samples[0].Gen0Collections,
                _samples[^1].Gen1Collections - _samples[0].Gen1Collections,
                _samples[^1].Gen2Collections - _samples[0].Gen2Collections,
                _samples.Max(s => s.DatabaseConnections),
                _samples.Max(s => s.RedisOpsPerSecond),
                Math.Max(0, _samples[^1].RedisTotalCommands - _samples[0].RedisTotalCommands));
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        try
        {
            await _loop;
        }
        catch (OperationCanceledException)
        {
        }

        _cts.Dispose();
        _process.Dispose();
    }

    private async Task SampleLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(500, _cts.Token);
                var now = DateTime.UtcNow;
                var cpu = _process.TotalProcessorTime;
                var wall = now - _lastSample;
                var cpuPercent = wall.TotalMilliseconds > 0
                    ? (cpu - _lastCpu).TotalMilliseconds / wall.TotalMilliseconds / Environment.ProcessorCount * 100
                    : 0;

                var redisStats = ReadRedisStats();
                var snapshot = new EnvironmentSnapshot(
                    Math.Max(0, cpuPercent),
                    _process.WorkingSet64 / (1024 * 1024),
                    _process.PrivateMemorySize64 / (1024 * 1024),
                    GC.GetTotalAllocatedBytes(precise: false) / (1024.0 * 1024),
                    GC.CollectionCount(0),
                    GC.CollectionCount(1),
                    GC.CollectionCount(2),
                    await ReadDatabaseConnectionsAsync(_cts.Token),
                    wall.TotalSeconds > 0
                        ? Math.Max(0, (redisStats.TotalCommands - _lastRedisCommands) / wall.TotalSeconds)
                        : 0,
                    redisStats.TotalCommands);

                lock (_samples)
                {
                    _samples.Add(snapshot);
                }

                _lastCpu = cpu;
                _lastSample = now;
                _lastRedisCommands = redisStats.TotalCommands;
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception)
            {
                // Infrastructure counters must never abort the load run.
            }
        }
    }

    private (long TotalCommands, long Instantaneous) ReadRedisStats()
    {
        using var client = new TcpClient();
        client.ReceiveTimeout = 1000;
        client.SendTimeout = 1000;
        client.Connect(_redisHost, _redisPort);
        using var stream = client.GetStream();
        var request = Encoding.ASCII.GetBytes("INFO stats\r\n");
        stream.Write(request);
        stream.Flush();

        var buffer = new byte[8192];
        var text = new StringBuilder();
        var expected = -1;
        while (text.Length < 128 || (expected > 0 && text.Length < expected + 2))
        {
            var bytesRead = stream.Read(buffer, 0, buffer.Length);
            if (bytesRead == 0)
            {
                break;
            }

            text.Append(Encoding.UTF8.GetString(buffer, 0, bytesRead));
            if (expected < 0)
            {
                var headerEnd = text.ToString().IndexOf("\r\n", StringComparison.Ordinal);
                if (headerEnd > 0 && text[0] == '$'
                    && int.TryParse(text.ToString(1, headerEnd - 1), out var length))
                {
                    expected = length;
                }
            }
        }

        long total = 0;
        long instantaneous = 0;
        foreach (var line in text.ToString().Split('\n'))
        {
            var parts = line.Trim().Split(':', 2);
            if (parts.Length != 2)
            {
                continue;
            }

            if (parts[0] == "total_commands_processed" && long.TryParse(parts[1], out var parsedTotal))
            {
                total = parsedTotal;
            }
            else if (parts[0] == "instantaneous_ops_per_sec" && long.TryParse(parts[1], out var parsedRate))
            {
                instantaneous = parsedRate;
            }
        }

        return (total, instantaneous);
    }

    private async Task<int> ReadDatabaseConnectionsAsync(CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND backend_type = 'client backend'",
            connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }
}
