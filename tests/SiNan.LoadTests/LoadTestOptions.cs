namespace SiNan.LoadTests;

public sealed record LoadTestOptions(
    int Users,
    int WarmupSeconds,
    int DurationSeconds,
    string PostgresConnectionString,
    string RedisConnectionString,
    string? ReportPath,
    string[] ScenarioFilter)
{
    public static LoadTestOptions Parse(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < args.Length; index++)
        {
            if (!args[index].StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            var key = args[index][2..];
            if (key.Equals("help", StringComparison.OrdinalIgnoreCase))
            {
                values[key] = "true";
                continue;
            }

            if (index + 1 >= args.Length)
            {
                throw new ArgumentException($"Missing value for --{key}");
            }

            values[key] = args[++index];
        }

        return new LoadTestOptions(
            int.TryParse(values.GetValueOrDefault("users"), out var users) ? users : 16,
            int.TryParse(values.GetValueOrDefault("warmup"), out var warmup) ? warmup : 2,
            int.TryParse(values.GetValueOrDefault("duration"), out var duration) ? duration : 10,
            values.GetValueOrDefault("postgres")
                ?? "Host=127.0.0.1;Port=5432;Database=postgres;Username=sinan;Password=sinan",
            values.GetValueOrDefault("redis") ?? "127.0.0.1:6379",
            values.GetValueOrDefault("report"),
            values.TryGetValue("scenario", out var scenario)
                ? scenario.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : []);
    }

    public bool Include(string name) => ScenarioFilter.Length == 0
        || ScenarioFilter.Any(item => name.Contains(item, StringComparison.OrdinalIgnoreCase));
}
