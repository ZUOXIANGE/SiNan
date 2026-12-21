namespace SiNan.Domain.Configuration;

/// <summary>
/// Key formats shared by the configuration domain and the Apollo adapter.
/// </summary>
public static class ApolloKeys
{
    /// <summary>Apollo release message key as it appears in protocol responses.</summary>
    public static string Protocol(string appId, string cluster, string namespaceName) =>
        $"{appId}+{cluster}+{namespaceName}";

    /// <summary>Internal notification key; environment aware to avoid cross environment echoes.</summary>
    public static string Internal(string environment, string appId, string cluster, string namespaceName) =>
        $"apollo:{environment}:{appId}+{cluster}+{namespaceName}";

    /// <summary>Removes the .properties suffix and trims the namespace name.</summary>
    public static string NormalizeNamespace(string namespaceName)
    {
        var normalized = namespaceName?.Trim() ?? string.Empty;
        return normalized.EndsWith(".properties", StringComparison.OrdinalIgnoreCase)
            ? normalized[..^".properties".Length]
            : normalized;
    }
}
