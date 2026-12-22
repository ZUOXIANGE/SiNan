using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SiNan.WebApi.RateLimiting;

public static class RateLimitingSetup
{
    /// <summary>
    /// Registers a partitioned global limiter. Management requests are unlimited;
    /// authentication, compatibility traffic and long lived streams each get their
    /// own partition so that one class of traffic cannot starve another.
    /// </summary>
    public static IServiceCollection AddSiNanRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<RateLimitingOptions>(configuration.GetSection(RateLimitingOptions.SectionName));

        var options = configuration.GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>()
                      ?? new RateLimitingOptions();

        if (!options.Enabled)
        {
            return services;
        }

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
                context => Partition(context, options));
        });

        return services;
    }

    private static RateLimitPartition<string> Partition(HttpContext context, RateLimitingOptions options)
    {
        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var path = context.Request.Path.Value ?? string.Empty;

        if (IsAuthentication(path))
        {
            return RateLimitPartition.GetFixedWindowLimiter(
                $"auth:{address}",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = options.AuthPermitLimit,
                    Window = TimeSpan.FromSeconds(options.AuthWindowSeconds),
                    QueueLimit = 0
                });
        }

        if (IsLongLived(path))
        {
            return RateLimitPartition.GetConcurrencyLimiter(
                $"stream:{address}",
                _ => new ConcurrencyLimiterOptions
                {
                    PermitLimit = options.ConcurrencyLimit,
                    QueueLimit = 0
                });
        }

        if (IsCompatibility(path))
        {
            return RateLimitPartition.GetFixedWindowLimiter(
                $"compatibility:{address}",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = options.CompatibilityPermitLimit,
                    Window = TimeSpan.FromSeconds(options.CompatibilityWindowSeconds),
                    QueueLimit = 0
                });
        }

        return RateLimitPartition.GetNoLimiter("management");
    }

    private static bool IsAuthentication(string path) =>
        path.StartsWith("/api/v1/auth/login", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/api/v1/auth/bootstrap", StringComparison.OrdinalIgnoreCase);

    /// <summary>Requests that hold a connection open for a long time.</summary>
    private static bool IsLongLived(string path) =>
        path.StartsWith("/notifications", StringComparison.OrdinalIgnoreCase)
        || path.Contains("/requestBiStream", StringComparison.OrdinalIgnoreCase);

    private static bool IsCompatibility(string path) =>
        path.StartsWith("/apollo/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/configs/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/services/config", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/notifications", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/nacos/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/Request/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/BiRequestStream/", StringComparison.OrdinalIgnoreCase);
}
