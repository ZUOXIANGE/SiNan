namespace SiNan.Compatibility;

/// <summary>
/// Conventions shared by the Apollo and Nacos protocol adapters. Kept protocol
/// agnostic (no SDK types, no domain entities); see ADR-0002.
/// </summary>
public static class CompatibilityConventions
{
    /// <summary>Nacos treats an empty tenant as the public namespace.</summary>
    public static string NormalizeTenant(string? tenant) =>
        string.IsNullOrWhiteSpace(tenant) ? "public" : tenant;

    /// <summary>Maps config format aliases used by Apollo/Nacos exports onto SiNan format names.</summary>
    public static string NormalizeFormat(string? format) => format?.Trim().ToLowerInvariant() switch
    {
        "yaml" or "yml" => "Yaml",
        "json" => "Json",
        "xml" => "Xml",
        "txt" or "text" => "Text",
        "toml" => "Toml",
        _ => "Properties"
    };
}
