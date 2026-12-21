namespace SiNan.WebApi.Assistant;

/// <summary>
/// AI assistant settings. The assistant always answers from the deterministic
/// platform analysis; when an OpenAI compatible endpoint is configured it also
/// summarises that analysis for the question. The platform never depends on a
/// model being reachable.
/// </summary>
public sealed class AssistantOptions
{
    public const string SectionName = "Assistant";

    /// <summary>OpenAI compatible chat completions endpoint.</summary>
    public string? Endpoint { get; set; }

    public string? ApiKey { get; set; }

    public string Model { get; set; } = "gpt-4o-mini";

    public int TimeoutSeconds { get; set; } = 30;

    public bool Enabled => !string.IsNullOrWhiteSpace(Endpoint) && !string.IsNullOrWhiteSpace(ApiKey);
}
