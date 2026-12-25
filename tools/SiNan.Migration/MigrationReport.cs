using System.Text.Json.Serialization;

namespace SiNan.Migration;

public sealed record MigrationReport
{
    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    [JsonPropertyName("dryRun")]
    public bool DryRun { get; init; }

    [JsonPropertyName("created")]
    public int Created { get; set; }

    [JsonPropertyName("skipped")]
    public int Skipped { get; set; }

    [JsonPropertyName("failed")]
    public int Failed { get; set; }

    [JsonPropertyName("items")]
    public List<MigrationEntry> Items { get; init; } = [];

    public MigrationReport(string source, bool dryRun)
    {
        Source = source;
        DryRun = dryRun;
    }
}

public sealed record MigrationEntry(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("detail")] string? Detail = null);

public sealed record ApolloNamespaceExport(
    string AppId,
    string Environment,
    string Cluster,
    string Namespace,
    string Format,
    bool IsPublic,
    IReadOnlyDictionary<string, string> Items,
    string? ReleaseKey,
    IReadOnlyDictionary<string, string>? PublishedItems);

public sealed record NacosConfigExport(
    string NamespaceId,
    string Group,
    string DataId,
    string Format,
    string Content);
