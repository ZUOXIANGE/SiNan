namespace SiNan.Infrastructure.Options;

/// <summary>
/// Token settings for management authentication. The token TTL default matches
/// the Nacos 3.3 default (18000 seconds) so that clients see a familiar shape.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "sinan";

    public string Audience { get; set; } = "sinan";

    public string SigningKey { get; set; } = string.Empty;

    public int TokenTtlSeconds { get; set; } = 18000;
}
