using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SiNan.Infrastructure.Options;
using StackExchange.Redis;

namespace SiNan.Infrastructure.Caching;

/// <summary>
/// Owns the process wide Redis connection. Connections are created lazily so that
/// hosts start even when Redis is temporarily unavailable.
/// </summary>
public sealed class RedisConnectionProvider : IAsyncDisposable
{
    private readonly Lazy<Task<IConnectionMultiplexer>> _connection;

    public RedisConnectionProvider(IOptions<InfrastructureOptions> options, ILogger<RedisConnectionProvider> logger)
    {
        var connectionString = options.Value.Redis.ConnectionString;
        _connection = new Lazy<Task<IConnectionMultiplexer>>(
            () => ConnectAsync(connectionString, logger),
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public Task<IConnectionMultiplexer> GetConnectionAsync() => _connection.Value;

    private static async Task<IConnectionMultiplexer> ConnectAsync(string connectionString, ILogger logger)
    {
        var configuration = ConfigurationOptions.Parse(connectionString);
        configuration.AbortOnConnectFail = false;

        logger.LogInformation("Connecting to Redis.");
        return await ConnectionMultiplexer.ConnectAsync(configuration);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection.IsValueCreated)
        {
            var connection = await _connection.Value;
            await connection.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }
}
