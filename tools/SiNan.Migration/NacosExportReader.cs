using System.IO.Compression;
using System.Text.Json;

namespace SiNan.Migration;

/// <summary>
/// Reads a Nacos configuration export (directory or ZIP archive) into SiNan
/// import records. Files are named by dataId; the parent folder, when present,
/// supplies the group name unless overridden. A sibling <c>metadata.json</c>
/// with explicit namespace/group/type entries takes precedence.
/// </summary>
public static class NacosExportReader
{
    public static async Task<IReadOnlyList<NacosConfigExport>> ReadAsync(
        string path,
        string defaultNamespaceId,
        string defaultGroup,
        CancellationToken cancellationToken = default)
    {
        var metadata = new Dictionary<string, ExportMetadata>(StringComparer.OrdinalIgnoreCase);
        var files = new List<(string Name, string Content)>();

        if (Directory.Exists(path))
        {
            var entries = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Select(file => (Name: Path.GetRelativePath(path, file).Replace('\\', '/'), File: file))
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            // Metadata may appear after the exported files; parse it first.
            foreach (var entry in entries.Where(entry =>
                         Path.GetFileName(entry.Name).Equals("metadata.json", StringComparison.OrdinalIgnoreCase)))
            {
                ParseMetadata(entry.Name, await File.ReadAllTextAsync(entry.File, cancellationToken), metadata);
            }

            foreach (var entry in entries)
            {
                if (Path.GetFileName(entry.Name).Equals("metadata.json", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                files.Add((entry.Name, await File.ReadAllTextAsync(entry.File, cancellationToken)));
            }
        }
        else if (File.Exists(path) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var archive = ZipFile.OpenRead(path);
            var entries = new List<(string Name, string Content)>();
            foreach (var entry in archive.Entries.Where(entry => entry.Length > 0))
            {
                await using var stream = entry.Open();
                using var reader = new StreamReader(stream);
                entries.Add((entry.FullName.Replace('\\', '/'), await reader.ReadToEndAsync(cancellationToken)));
            }

            foreach (var entry in entries.Where(entry =>
                         Path.GetFileName(entry.Name).Equals("metadata.json", StringComparison.OrdinalIgnoreCase)))
            {
                ParseMetadata(entry.Name, entry.Content, metadata);
            }

            files.AddRange(entries.Where(entry =>
                !Path.GetFileName(entry.Name).Equals("metadata.json", StringComparison.OrdinalIgnoreCase)));
        }
        else
        {
            throw new FileNotFoundException("Nacos export directory or zip was not found.", path);
        }

        return files.Select(file =>
        {
            var fileName = Path.GetFileName(file.Name);
            var parent = Path.GetDirectoryName(file.Name)?.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)
                .LastOrDefault();

            metadata.TryGetValue(file.Name.Replace('\\', '/'), out var meta);
            var group = meta?.Group ?? (parent is not null && parent != "." ? parent : defaultGroup);
            var namespaceId = meta?.NamespaceId ?? defaultNamespaceId;
            var format = ApolloMySqlReader.NormalizeFormat(meta?.Type ?? Path.GetExtension(fileName).TrimStart('.'));

            return new NacosConfigExport(namespaceId, group, fileName, format, file.Content);
        }).ToArray();
    }

    private static void ParseMetadata(
        string normalized,
        string content,
        Dictionary<string, ExportMetadata> metadata)
    {
        using var document = JsonDocument.Parse(content);
        var entries = document.RootElement.ValueKind == JsonValueKind.Array
            ? document.RootElement.EnumerateArray()
            : document.RootElement.TryGetProperty("configs", out var configs)
                ? configs.EnumerateArray()
                : [];

        foreach (var item in entries)
        {
            var key = item.TryGetProperty("path", out var pathProp)
                ? pathProp.GetString()
                : item.TryGetProperty("dataId", out var dataIdProp)
                    ? dataIdProp.GetString()
                    : null;

            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            var folder = Path.GetDirectoryName(normalized)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(folder))
            {
                key = $"{folder}/{key}";
            }

            metadata[key] = new ExportMetadata(
                item.TryGetProperty("namespaceId", out var ns) ? ns.GetString() : null,
                item.TryGetProperty("group", out var group) ? group.GetString() : null,
                item.TryGetProperty("type", out var type) ? type.GetString() : null);
        }
    }

    private sealed record ExportMetadata(string? NamespaceId, string? Group, string? Type);
}
