namespace SiNan.Compatibility.Apollo;

/// <summary>
/// Apollo adapter settings. The adapter serves every environment on one host, so
/// clients address an environment through the <c>/apollo/{env}</c> prefix; the
/// root level endpoints use <see cref="DefaultEnvironment"/>.
/// </summary>
public sealed class ApolloOptions
{
    public const string SectionName = "Apollo";

    public string DefaultEnvironment { get; set; } = "DEV";

    /// <summary>Long polling timeout in seconds; Apollo clamps it to 1..90.</summary>
    public int LongPollingTimeoutSeconds { get; set; } = 60;

    public string ServiceName { get; set; } = "sinan-configservice";

    /// <summary>Overrides the base URL advertised by the meta service.</summary>
    public string? HomepageUrl { get; set; }

    /// <summary>
    /// Static admin tokens accepted by the Apollo admin compatibility endpoints.
    /// Empty by default; a configured token grants full access and must only be
    /// used for trusted automation.
    /// </summary>
    public IList<string> AdminTokens { get; set; } = [];

    /// <summary>Long polling requests held open simultaneously per node (R11).</summary>
    public int MaxLongPollingRequests { get; set; } = 2000;
}
