using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using Com.Ctrip.Framework.Apollo;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;
using MySqlConnector;

namespace SiNan.Verification.ApolloNet;

/// <summary>
/// Phase 0 compatibility probe: drives a real Apollo 3.1.0 config service with the
/// official Apollo .NET client (unmodified) from a .NET 11 process, and records the
/// exact HTTP exchanges the client performs.
/// Configuration rows are seeded/published through MySQL, standing in for the admin
/// service, so the probe does not depend on portal/OpenAPI authentication.
/// </summary>
internal static class Program
{
    private static readonly List<StepResult> Results = new();

    private static string _configServer = "http://127.0.0.1:18081";
    private static string _mysql = "127.0.0.1:13306";
    private static string _mysqlPassword = "apollo";
    private static string _appId = "sinan-probe";
    private const string Cluster = "default";
    private const string Namespace = "application";
    private const string Key = "sinan.probe";

    private static async Task<int> Main(string[] args)
    {
        _configServer = Env("APOLLO_CONFIG_SERVER", _configServer);
        _mysql = Env("APOLLO_MYSQL", _mysql);
        _mysqlPassword = Env("APOLLO_MYSQL_PASSWORD", _mysqlPassword);
        _appId = Env("APOLLO_APP_ID", _appId);
        var reportPath = args.Length > 0 ? args[0] : "apollo-net-probe-results.json";

        var runId = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmss");
        var cacheDir = Path.Combine(Path.GetTempPath(), $"sinan-apollo-probe-{runId}");
        Directory.CreateDirectory(cacheDir);

        await RunAsync("environment", () => Task.FromResult(EnvironmentInfo()));

        var initialValue = $"v1-{runId}";
        await RunAsync("seed_database", () => SeedAsync(initialValue));

        var recorder = new RecordingHandler(new HttpClientHandler());
        IConfigurationRoot? root = null;
        ApolloOptions? options = null;

        await RunAsync("client_initial_load", async () =>
        {
            options = new ApolloOptions
            {
                AppId = _appId,
                ConfigServer = [_configServer],
                Namespaces = [Namespace],
                LocalCacheDir = cacheDir,
                Timeout = 5000,
                RefreshInterval = 60_000,
                HttpMessageHandler = recorder
            };

            var builder = new ConfigurationBuilder();
            builder.AddApollo(options);
            root = builder.Build();

            var sw = Stopwatch.StartNew();
            string? value = null;
            while (sw.Elapsed < TimeSpan.FromSeconds(30))
            {
                value = root[Key];
                if (value == initialValue)
                {
                    break;
                }

                await Task.Delay(100);
            }

            if (value != initialValue)
            {
                throw new InvalidOperationException($"expected '{initialValue}', got '{value ?? "<null>"}'");
            }

            return $"initial value loaded in {sw.ElapsedMilliseconds} ms; exchanges={recorder.Exchanges.Count}";
        });

        if (root is null)
        {
            return await FinishAsync(reportPath, runId, recorder, exitCode: 1);
        }

        await RunAsync("long_poll_push", async () =>
        {
            var updatedValue = $"v2-{runId}";
            var changed = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = ChangeToken.OnChange(
                () => root.GetReloadToken(),
                () => changed.TrySetResult(root[Key]));

            var sw = Stopwatch.StartNew();
            await PublishAsync(updatedValue);

            var completed = await Task.WhenAny(changed.Task, Task.Delay(TimeSpan.FromSeconds(45)));
            if (completed != changed.Task)
            {
                throw new InvalidOperationException(
                    $"no change notification within 45s; current value='{root[Key] ?? "<null>"}'");
            }

            var observed = await changed.Task;
            if (observed != updatedValue)
            {
                throw new InvalidOperationException($"change notification carried '{observed}', expected '{updatedValue}'");
            }

            return $"change pushed and applied in {sw.ElapsedMilliseconds} ms; exchanges={recorder.Exchanges.Count}";
        });

        await RunAsync("local_cache_file", async () =>
        {
            await Task.Delay(300);
            var files = Directory.GetFiles(cacheDir, "*", SearchOption.AllDirectories);
            if (files.Length == 0)
            {
                throw new InvalidOperationException($"no cache files under {cacheDir}");
            }

            var details = new List<string>();
            foreach (var file in files)
            {
                var content = await File.ReadAllTextAsync(file);
                details.Add($"{Path.GetFileName(file)}={(content.Contains(Key, StringComparison.Ordinal) ? "contains-key" : "no-key")}");
            }

            return $"cacheDir={cacheDir}; files=[{string.Join(", ", details)}]";
        });

        await RunInfoAsync("missing_namespace_behaviour", async () =>
        {
            var secondOptions = new ApolloOptions
            {
                AppId = _appId,
                ConfigServer = [_configServer],
                Namespaces = ["sinan-absent"],
                LocalCacheDir = Path.Combine(cacheDir, "absent"),
                Timeout = 5000,
                HttpMessageHandler = new HttpClientHandler()
            };

            try
            {
                var builder = new ConfigurationBuilder();
                builder.AddApollo(secondOptions);
                var secondRoot = builder.Build();
                var value = secondRoot[Key];
                return $"missing namespace loaded without error; value='{value ?? "<null>"}'";
            }
            catch (Exception ex)
            {
                return $"missing namespace threw {ex.GetType().Name}: {Truncate(ex.Message, 220)}";
            }
        });

        await RunInfoAsync("http_trace_summary", () => Task.FromResult(SummarizeTrace(recorder)));

        return await FinishAsync(reportPath, runId, recorder, exitCode: Results.Any(r => r.Status == "fail") ? 1 : 0);
    }

    private static string ConnectionString()
    {
        var builder = new MySqlConnectionStringBuilder
        {
            Server = _mysql.Split(':')[0],
            Port = _mysql.Contains(':') ? uint.Parse(_mysql.Split(':')[1]) : 3306u,
            UserID = "root",
            Password = _mysqlPassword,
            Database = "ApolloConfigDB",
            AllowUserVariables = true
        };

        return builder.ConnectionString;
    }

    private static async Task<string> SeedAsync(string value)
    {
        await using var connection = new MySqlConnection(ConnectionString());
        await connection.OpenAsync();

        var message = $"{_appId}+{Cluster}+{Namespace}";

        await ExecuteAsync(connection, "DELETE FROM Item WHERE NamespaceId IN (SELECT Id FROM Namespace WHERE AppId=@appId)", ("@appId", _appId));
        await ExecuteAsync(connection, "DELETE FROM `Release` WHERE AppId=@appId", ("@appId", _appId));
        await ExecuteAsync(connection, "DELETE FROM ReleaseMessage WHERE Message=@message", ("@message", message));
        await ExecuteAsync(connection, "DELETE FROM Namespace WHERE AppId=@appId", ("@appId", _appId));
        await ExecuteAsync(connection, "DELETE FROM Cluster WHERE AppId=@appId", ("@appId", _appId));
        await ExecuteAsync(connection, "DELETE FROM AppNamespace WHERE AppId=@appId", ("@appId", _appId));
        await ExecuteAsync(connection, "DELETE FROM App WHERE AppId=@appId", ("@appId", _appId));

        await ExecuteAsync(connection,
            "INSERT INTO App (AppId, Name, OrgId, OrgName, OwnerName, OwnerEmail, DataChange_CreatedBy) " +
            "VALUES (@appId, 'SiNan Probe', '1', 'SiNan', 'sinan', 'sinan@example.com', 'sinan')",
            ("@appId", _appId));

        await ExecuteAsync(connection,
            "INSERT INTO AppNamespace (Name, AppId, Format, IsPublic, Comment, DataChange_CreatedBy) " +
            "VALUES (@name, @appId, 'properties', b'0', 'sinan probe', 'sinan')",
            ("@name", Namespace), ("@appId", _appId));

        await ExecuteAsync(connection,
            "INSERT INTO Cluster (Name, AppId, Comment, DataChange_CreatedBy) VALUES (@name, @appId, 'sinan probe', 'sinan')",
            ("@name", Cluster), ("@appId", _appId));

        await ExecuteAsync(connection,
            "INSERT INTO Namespace (AppId, ClusterName, NamespaceName, DataChange_CreatedBy) VALUES (@appId, @cluster, @namespace, 'sinan')",
            ("@appId", _appId), ("@cluster", Cluster), ("@namespace", Namespace));

        await using var idCommand = new MySqlCommand("SELECT Id FROM Namespace WHERE AppId=@appId AND ClusterName=@cluster AND NamespaceName=@namespace", connection);
        idCommand.Parameters.AddWithValue("@appId", _appId);
        idCommand.Parameters.AddWithValue("@cluster", Cluster);
        idCommand.Parameters.AddWithValue("@namespace", Namespace);
        var namespaceId = Convert.ToInt64(await idCommand.ExecuteScalarAsync());

        await ExecuteAsync(connection,
            "INSERT INTO Item (NamespaceId, `Key`, Type, Value, Comment, LineNum, DataChange_CreatedBy) " +
            "VALUES (@namespaceId, @key, 0, @value, 'sinan probe', 1, 'sinan')",
            ("@namespaceId", namespaceId), ("@key", Key), ("@value", value));

        var releaseKey = await PublishInternalAsync(connection, value);
        return $"seeded app='{_appId}', namespaceId={namespaceId}, message='{message}', releaseKey='{releaseKey}'";
    }

    private static async Task PublishAsync(string value)
    {
        await using var connection = new MySqlConnection(ConnectionString());
        await connection.OpenAsync();
        await PublishInternalAsync(connection, value);
    }

    private static async Task<string> PublishInternalAsync(MySqlConnection connection, string value)
    {
        var releaseKey = $"{_appId}+{Cluster}+{Namespace}+{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
        var configurations = JsonSerializer.Serialize(new Dictionary<string, string> { [Key] = value });
        var message = $"{_appId}+{Cluster}+{Namespace}";

        await ExecuteAsync(connection,
            "INSERT INTO `Release` (ReleaseKey, Name, Comment, AppId, ClusterName, NamespaceName, Configurations, IsAbandoned, DataChange_CreatedBy) " +
            "VALUES (@releaseKey, 'sinan-probe', 'sinan probe', @appId, @cluster, @namespace, @configurations, b'0', 'sinan')",
            ("@releaseKey", releaseKey), ("@appId", _appId), ("@cluster", Cluster),
            ("@namespace", Namespace), ("@configurations", configurations));

        await ExecuteAsync(connection, "INSERT INTO ReleaseMessage (Message) VALUES (@message)", ("@message", message));
        return releaseKey;
    }

    private static async Task ExecuteAsync(MySqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new MySqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static string SummarizeTrace(RecordingHandler recorder)
    {
        var exchanges = recorder.Exchanges;
        var grouped = exchanges
            .GroupBy(e => $"{e.Method} {e.Path}")
            .Select(g => $"{g.Key} x{g.Count()} (status: {string.Join("/", g.Select(x => x.Status).Distinct())}, maxDuration={g.Max(x => x.DurationMs):0}ms)");

        return $"total={exchanges.Count}; {string.Join(" | ", grouped)}";
    }

    private static string EnvironmentInfo()
    {
        var core = typeof(ApolloOptions).Assembly;
        var integration = typeof(Microsoft.Extensions.Configuration.ApolloConfigurationExtensions).Assembly;

        static string Describe(Assembly assembly) =>
            $"{assembly.GetName().Name} {assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? assembly.GetName().Version?.ToString() ?? "?"} " +
            $"assetTFM={assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName ?? "?"}";

        return $"runtime={RuntimeInformation.FrameworkDescription}; os={RuntimeInformation.OSDescription}; " +
               $"core=[{Describe(core)}]; integration=[{Describe(integration)}]; " +
               $"probeTFM={Assembly.GetEntryAssembly()?.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName}";
    }

    private static async Task<int> FinishAsync(string reportPath, string runId, RecordingHandler recorder, int exitCode)
    {
        var report = new
        {
            probe = "apollo-net",
            generatedAtUtc = DateTimeOffset.UtcNow,
            runId,
            apollo = new
            {
                image = "apolloconfig/apollo-configservice:3.1.0",
                digest = "sha256:5feceece749fdc05f763d47172339d53fabbc8896b60794956809e3c94eaa941",
                gitTag = "v3.1.0",
                commit = "5849bdc9edc45a1323eafba5ee022ffdb5f32d91",
                configServer = _configServer,
                appId = _appId,
                cluster = Cluster,
                @namespace = Namespace
            },
            sdk = new
            {
                packages = "Com.Ctrip.Framework.Apollo 3.0.0 + Com.Ctrip.Framework.Apollo.Configuration 3.0.0",
                gitTag = "v3.0.0",
                commit = "e81d542ed3bde91245ea3294957716709b61913b"
            },
            summary = new
            {
                pass = Results.Count(r => r.Status == "pass"),
                fail = Results.Count(r => r.Status == "fail"),
                info = Results.Count(r => r.Status == "info")
            },
            results = Results,
            httpExchanges = recorder.Exchanges
        };

        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        var directory = Path.GetDirectoryName(Path.GetFullPath(reportPath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(reportPath, json);
        Console.WriteLine();
        Console.WriteLine($"report written to {Path.GetFullPath(reportPath)}");
        Console.WriteLine($"pass={report.summary.pass} fail={report.summary.fail} info={report.summary.info}");
        return exitCode;
    }

    private static async Task RunAsync(string name, Func<Task<string>> body)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var detail = await body();
            Record(name, "pass", sw.Elapsed.TotalMilliseconds, detail, null);
        }
        catch (Exception ex)
        {
            Record(name, "fail", sw.Elapsed.TotalMilliseconds, ex.GetType().Name, Truncate(ex.Message, 500));
        }
    }

    private static async Task RunInfoAsync(string name, Func<Task<string>> body)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var detail = await body();
            Record(name, "info", sw.Elapsed.TotalMilliseconds, detail, null);
        }
        catch (Exception ex)
        {
            Record(name, "info", sw.Elapsed.TotalMilliseconds, $"collection failed: {ex.GetType().Name}", Truncate(ex.Message, 300));
        }
    }

    private static void Record(string name, string status, double durationMs, string detail, string? error)
    {
        Results.Add(new StepResult(name, status, Math.Round(durationMs, 1), detail, error));
        Console.WriteLine($"[{status.ToUpperInvariant()}] {name} ({durationMs:0} ms) {detail}" +
                          (error is null ? string.Empty : $" | ERROR: {error}"));
    }

    private static string Env(string name, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max] + "...";

    private sealed record StepResult(string Name, string Status, double DurationMs, string Detail, string? Error);

    private sealed record HttpExchange(
        DateTimeOffset At,
        string Method,
        string Path,
        string Query,
        string? RequestBody,
        int Status,
        string? ResponseBody,
        double DurationMs);

    private sealed class RecordingHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        private readonly object _gate = new();
        private readonly List<HttpExchange> _exchanges = new();

        public List<HttpExchange> Exchanges
        {
            get
            {
                lock (_gate)
                {
                    return _exchanges.ToList();
                }
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var sw = Stopwatch.StartNew();
            var requestBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            var response = await base.SendAsync(request, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

            var uri = request.RequestUri;
            var exchange = new HttpExchange(
                DateTimeOffset.UtcNow,
                request.Method.Method,
                uri?.AbsolutePath ?? string.Empty,
                uri?.Query ?? string.Empty,
                requestBody is null ? null : Truncate(requestBody, 500),
                (int)response.StatusCode,
                Truncate(responseBody, 800),
                Math.Round(sw.Elapsed.TotalMilliseconds, 1));

            lock (_gate)
            {
                _exchanges.Add(exchange);
            }

            return response;
        }
    }
}
