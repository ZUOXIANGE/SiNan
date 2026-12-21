using Microsoft.Extensions.Diagnostics.HealthChecks;
using SiNan.Infrastructure.Caching;

namespace SiNan.Infrastructure.HealthChecks;

internal sealed class RedisHealthCheck(RedisConnectionProvider connectionProvider) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var connection = await connectionProvider.GetConnectionAsync();
            var latency = await connection.GetDatabase().PingAsync();
            return HealthCheckResult.Healthy($"Redis is reachable ({latency.TotalMilliseconds:0} ms).");
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("Redis is not reachable.", exception);
        }
    }
}
