using System.Text.Json;

namespace SiNan.Migration;

/// <summary>
/// si nan-migrate: imports existing Apollo / Nacos configuration into SiNan
/// through the management API (risk R8, debt 36).
/// </summary>
public static class Program
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static async Task<int> Main(string[] args) => await RunAsync(args, Console.Out);

    /// <summary>Runnable entry point for both the CLI and integration tests.</summary>
    public static async Task<int> RunAsync(string[] args, TextWriter output, HttpClient? http = null)
    {
        try
        {
            var options = Parse(args);
            if (options.Help)
            {
                PrintHelp(output);
                return 0;
            }

            var ownedHttp = http is null;
            http ??= new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            try
            {
                return await ExecuteAsync(args, output, http, options);
            }
            finally
            {
                if (ownedHttp)
                {
                    http.Dispose();
                }
            }
        }
        catch (Exception exception)
        {
            await output.WriteLineAsync($"Migration failed: {exception.Message}");
            return 1;
        }
    }

    private static async Task<int> ExecuteAsync(
        string[] args,
        TextWriter output,
        HttpClient http,
        MigrationOptions options)
    {
        try
        {
            var api = new MigrationApiClient(http, options.Api, options.Token);
            var report = options.Mode switch
            {
                "apollo-mysql" => await MigrateApolloAsync(options, api, output),
                "nacos-export" => await MigrateNacosAsync(options, api, output),
                _ => throw new ArgumentException($"Unknown migration mode '{options.Mode}'. Use --help.")
            };

            if (!string.IsNullOrWhiteSpace(options.ReportPath))
            {
                await File.WriteAllTextAsync(options.ReportPath, JsonSerializer.Serialize(report, Json));
                await output.WriteLineAsync($"Report written to {options.ReportPath}");
            }

            await output.WriteLineAsync(
                $"Done: created={report.Created}, skipped={report.Skipped}, failed={report.Failed}");

            return report.Failed == 0 ? 0 : 1;
        }
        catch (Exception exception)
        {
            await output.WriteLineAsync($"Migration failed: {exception.Message}");
            return 1;
        }
    }

    private static async Task<MigrationReport> MigrateApolloAsync(
        MigrationOptions options,
        MigrationApiClient api,
        TextWriter output)
    {
        var namespaces = await ApolloMySqlReader.ReadAsync(options.MySql!, options.Environment);
        var report = new MigrationReport("apollo-mysql", options.DryRun);

        foreach (var item in namespaces)
        {
            var key = $"{item.AppId}/{item.Environment}/{item.Cluster}/{item.Namespace}";
            try
            {
                var existing = await api.FindApolloScopeAsync(
                    item.AppId,
                    item.Environment,
                    item.Cluster,
                    item.Namespace,
                    CancellationToken.None);

                if (existing is not null && !options.UpdateExisting)
                {
                    report.Skipped++;
                    report.Items.Add(new MigrationEntry(key, "skipped", "scope already exists"));
                    continue;
                }

                if (options.DryRun)
                {
                    var published = item.PublishedItems ?? item.Items;
                    report.Created++;
                    report.Items.Add(new MigrationEntry(key, "dry-run", $"{published.Count} item(s)"));
                    await output.WriteLineAsync($"[dry-run] apollo {key}: {published.Count} item(s)");
                    continue;
                }

                var scopeId = existing ?? await api.CreateApolloScopeAsync(
                    item.AppId,
                    item.Environment,
                    item.Cluster,
                    item.Namespace,
                    item.Format,
                    item.IsPublic,
                    CancellationToken.None);

                // Draft items restore the editing state; the latest release is
                // then published so clients see the same values as in Apollo.
                foreach (var (itemKey, value) in item.Items)
                {
                    await api.PutItemAsync(scopeId, itemKey, value, CancellationToken.None);
                }

                var publishedItems = item.PublishedItems ?? item.Items;
                foreach (var (itemKey, value) in publishedItems)
                {
                    if (!item.Items.ContainsKey(itemKey))
                    {
                        await api.PutItemAsync(scopeId, itemKey, value, CancellationToken.None);
                    }
                }

                if (publishedItems.Count > 0)
                {
                    await api.PublishAsync(scopeId, $"migrated-{item.ReleaseKey ?? "draft"}", CancellationToken.None);
                }

                report.Created++;
                report.Items.Add(new MigrationEntry(key, "created", $"{publishedItems.Count} published item(s)"));
                await output.WriteLineAsync($"[created] apollo {key}");
            }
            catch (Exception exception)
            {
                report.Failed++;
                report.Items.Add(new MigrationEntry(key, "failed", exception.Message));
                await output.WriteLineAsync($"[failed] apollo {key}: {exception.Message}");
            }
        }

        return report;
    }

    private static async Task<MigrationReport> MigrateNacosAsync(
        MigrationOptions options,
        MigrationApiClient api,
        TextWriter output)
    {
        var configs = await NacosExportReader.ReadAsync(
            options.Input!,
            options.NamespaceId,
            options.Group,
            CancellationToken.None);
        var report = new MigrationReport("nacos-export", options.DryRun);

        foreach (var item in configs)
        {
            var key = $"{item.NamespaceId}/{item.Group}/{item.DataId}";
            try
            {
                var existing = await api.FindNacosScopeAsync(
                    item.NamespaceId,
                    item.Group,
                    item.DataId,
                    CancellationToken.None);

                if (existing is not null && !options.UpdateExisting)
                {
                    report.Skipped++;
                    report.Items.Add(new MigrationEntry(key, "skipped", "scope already exists"));
                    continue;
                }

                if (options.DryRun)
                {
                    report.Created++;
                    report.Items.Add(new MigrationEntry(key, "dry-run", $"{item.Content.Length} chars"));
                    await output.WriteLineAsync($"[dry-run] nacos {key}");
                    continue;
                }

                var scopeId = existing ?? await api.CreateNacosScopeAsync(
                    item.NamespaceId,
                    item.Group,
                    item.DataId,
                    item.Format,
                    CancellationToken.None);

                await api.PutContentAsync(scopeId, item.Content, CancellationToken.None);
                await api.PublishAsync(scopeId, "migrated", CancellationToken.None);

                report.Created++;
                report.Items.Add(new MigrationEntry(key, "created", $"{item.Content.Length} chars"));
                await output.WriteLineAsync($"[created] nacos {key}");
            }
            catch (Exception exception)
            {
                report.Failed++;
                report.Items.Add(new MigrationEntry(key, "failed", exception.Message));
                await output.WriteLineAsync($"[failed] nacos {key}: {exception.Message}");
            }
        }

        return report;
    }

    private static MigrationOptions Parse(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < args.Length; index++)
        {
            var arg = args[index];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            var separator = arg.IndexOf('=');
            if (separator > 0)
            {
                values[arg[2..separator]] = arg[(separator + 1)..];
            }
            else if (index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                values[arg[2..]] = args[++index];
            }
            else
            {
                flags.Add(arg[2..]);
            }
        }

        var mode = args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal)) ?? string.Empty;
        var options = new MigrationOptions
        {
            Mode = mode,
            Help = flags.Contains("help") || mode is "" or "help",
            MySql = values.GetValueOrDefault("mysql"),
            Input = values.GetValueOrDefault("input"),
            Api = values.GetValueOrDefault("api") ?? "http://127.0.0.1:5080",
            Token = values.GetValueOrDefault("token") ?? string.Empty,
            Environment = values.GetValueOrDefault("environment") ?? "DEV",
            NamespaceId = values.GetValueOrDefault("namespace") ?? "public",
            Group = values.GetValueOrDefault("group") ?? "DEFAULT_GROUP",
            ReportPath = values.GetValueOrDefault("report"),
            DryRun = flags.Contains("dry-run"),
            UpdateExisting = flags.Contains("update-existing")
        };

        if (!options.Help)
        {
            if (mode == "apollo-mysql" && string.IsNullOrWhiteSpace(options.MySql))
            {
                throw new ArgumentException("--mysql <connection-string> is required for apollo-mysql.");
            }

            if (mode == "nacos-export" && string.IsNullOrWhiteSpace(options.Input))
            {
                throw new ArgumentException("--input <directory-or-zip> is required for nacos-export.");
            }

            if (string.IsNullOrWhiteSpace(options.Token))
            {
                throw new ArgumentException("--token <bearer-token> is required.");
            }
        }

        return options;
    }

    private static void PrintHelp(TextWriter output)
    {
        output.WriteLine("""
            si nan-migrate — import existing Apollo / Nacos configuration into SiNan

            Usage:
              sinan-migrate apollo-mysql --mysql "<MySQL connection string>" --api http://host --token <bearer> [--environment DEV] [--dry-run] [--update-existing] [--report file.json]
              sinan-migrate nacos-export --input <dir-or-zip> --api http://host --token <bearer> [--namespace public] [--group DEFAULT_GROUP] [--dry-run] [--update-existing] [--report file.json]

            Mapping details: docs/migration/configuration-migration.md
            """);
    }

    private sealed class MigrationOptions
    {
        public string Mode { get; init; } = string.Empty;
        public bool Help { get; init; }
        public string? MySql { get; init; }
        public string? Input { get; init; }
        public string Api { get; init; } = "http://127.0.0.1:5080";
        public string Token { get; init; } = string.Empty;
        public string Environment { get; init; } = "DEV";
        public string NamespaceId { get; init; } = "public";
        public string Group { get; init; } = "DEFAULT_GROUP";
        public string? ReportPath { get; init; }
        public bool DryRun { get; init; }
        public bool UpdateExisting { get; init; }
    }
}
