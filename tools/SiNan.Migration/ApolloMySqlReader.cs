using System.Data;
using System.Text.Json;
using MySqlConnector;

namespace SiNan.Migration;

/// <summary>
/// Reads Apollo 3.x configuration from its MySQL database (ApolloConfigDB).
/// Only configuration namespaces and their latest release are read; no writes
/// are performed against the source database.
/// </summary>
public static class ApolloMySqlReader
{
    public static async Task<IReadOnlyList<ApolloNamespaceExport>> ReadAsync(
        string connectionString,
        string environment = "DEV",
        CancellationToken cancellationToken = default)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        var namespaces = new List<(long Id, string AppId, string Cluster, string Name, string Format, bool IsPublic)>();
        await using (var command = new MySqlCommand(
            "SELECT Id, AppId, ClusterName, NamespaceName, Format, IsPublic FROM `Namespace` ORDER BY Id",
            connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                namespaces.Add((
                    reader.GetInt64("Id"),
                    reader.GetString("AppId"),
                    reader.GetString("ClusterName"),
                    reader.GetString("NamespaceName"),
                    reader.IsDBNull("Format") ? "properties" : reader.GetString("Format"),
                    reader.GetInt32("IsPublic") != 0));
            }
        }

        var itemsByNamespace = new Dictionary<long, Dictionary<string, string>>();
        await using (var command = new MySqlCommand(
            "SELECT NamespaceId, `Key`, `Value` FROM `Item` WHERE IsDeleted = 0 ORDER BY LineNum",
            connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var namespaceId = reader.GetInt64("NamespaceId");
                if (!itemsByNamespace.TryGetValue(namespaceId, out var items))
                {
                    items = new Dictionary<string, string>(StringComparer.Ordinal);
                    itemsByNamespace[namespaceId] = items;
                }

                items[reader.GetString("Key")] = reader.IsDBNull("Value") ? string.Empty : reader.GetString("Value");
            }
        }

        var releasedByNamespace = new Dictionary<long, (string ReleaseKey, Dictionary<string, string> Configurations)>();
        await using (var command = new MySqlCommand(
            "SELECT NamespaceId, ReleaseKey, Configurations FROM `Release` ORDER BY Id",
            connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var configurations = reader.IsDBNull("Configurations")
                    ? new Dictionary<string, string>()
                    : JsonSerializer.Deserialize<Dictionary<string, string>>(reader.GetString("Configurations"))
                      ?? new Dictionary<string, string>();

                releasedByNamespace[reader.GetInt64("NamespaceId")] =
                    (reader.GetString("ReleaseKey"), configurations);
            }
        }

        return namespaces.Select(item =>
        {
            itemsByNamespace.TryGetValue(item.Id, out var draft);
            releasedByNamespace.TryGetValue(item.Id, out var released);

            return new ApolloNamespaceExport(
                item.AppId,
                environment,
                item.Cluster,
                item.Name,
                NormalizeFormat(item.Format),
                item.IsPublic,
                draft ?? new Dictionary<string, string>(),
                released.ReleaseKey,
                released.Configurations);
        }).ToArray();
    }

    public static string NormalizeFormat(string format) => format.ToLowerInvariant() switch
    {
        "yaml" or "yml" => "Yaml",
        "json" => "Json",
        "xml" => "Xml",
        "txt" or "text" => "Text",
        _ => "Properties"
    };
}
