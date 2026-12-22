namespace SiNan.WebApi.RateLimiting;

/// <summary>
/// Quotas that protect the management plane and the compatibility surface
/// (risks R10 and R11). Limits are per client address; they can be tuned or
/// switched off through configuration.
/// </summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; set; } = true;

    /// <summary>Sign in and bootstrap attempts per window and client address.</summary>
    public int AuthPermitLimit { get; set; } = 20;

    public int AuthWindowSeconds { get; set; } = 60;

    /// <summary>
    /// Compatibility requests per window and client address: Apollo and Nacos
    /// clients are chatty, so the quota is generous by design.
    /// </summary>
    public int CompatibilityPermitLimit { get; set; } = 6000;

    public int CompatibilityWindowSeconds { get; set; } = 60;

    /// <summary>
    /// Concurrent long lived streams per client address: Apollo long polling and
    /// the Nacos bi-directional stream. Without a cap a single client can hold
    /// every worker thread of a node.
    /// </summary>
    public int ConcurrencyLimit { get; set; } = 200;
}
