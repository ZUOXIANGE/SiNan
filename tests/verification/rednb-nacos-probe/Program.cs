using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using RedNb.Nacos;
using RedNb.Nacos.Config;
using RedNb.Nacos.Grpc;
using RedNb.Nacos.Http;
using RedNb.Nacos.Naming;

namespace SiNan.Verification.RedNbNacos;

/// <summary>
/// Phase 0 compatibility probe: drives a real Nacos 3.3.1 server with the
/// RedNb.Nacos SDK from a .NET 11 process and records observed behaviour.
/// The probe asserts nothing about SiNan; it only produces evidence.
/// </summary>
internal static class Program
{
    private static readonly List<StepResult> Results = new();
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    private static string _server = "localhost:18848";
    private static string _console = "localhost:18080";
    private static string _username = "nacos";
    private static string _password = "nacos";
    private static string _namespace = string.Empty;
    private const string Group = "DEFAULT_GROUP";

    private static async Task<int> Main(string[] args)
    {
        _server = Env("NACOS_SERVER", _server);
        _console = Env("NACOS_CONSOLE", _console);
        _username = Env("NACOS_USERNAME", _username);
        _password = Env("NACOS_PASSWORD", _password);
        _namespace = Env("NACOS_NAMESPACE", _namespace);
        var reportPath = args.Length > 0 ? args[0] : "rednb-nacos-probe-results.json";
        var restartContainer = Env("PROBE_RESTART_CONTAINER", string.Empty);

        var runId = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmss");
        var dataId = $"sinan-probe-{runId}.properties";
        var serviceName = $"sinan-probe-service-{runId}";
        var persistentServiceName = $"{serviceName}-persistent";

        await RunAsync("environment", () => Task.FromResult(EnvironmentInfo()));

        await RunExpectFailureAsync("auth_anonymous_rejected", async () =>
        {
            await using var cfg = await NacosGrpcFactory.CreateConfigServiceAsync(AnonymousOptions());
            var value = await cfg.GetConfigAsync($"{dataId}-anonymous", Group, 3000);
            return $"anonymous read returned '{value ?? "<null>"}'";
        });

        await RunExpectFailureAsync("auth_wrong_password_rejected", async () =>
        {
            await using var cfg = await NacosGrpcFactory.CreateConfigServiceAsync(Options(_username, "wrong-password"));
            var value = await cfg.GetConfigAsync($"{dataId}-wrong", Group, 3000);
            return $"read with wrong password returned '{value ?? "<null>"}'";
        });

        IConfigService? listenerService = null;
        IConfigService? publisherService = null;
        INamingService? namingService = null;
        var configRecorder = new ConfigRecorder();
        var namingRecorder = new NamingRecorder();

        await RunAsync("grpc_connect", async () =>
        {
            listenerService = await NacosGrpcFactory.CreateConfigServiceAsync(Options());
            publisherService = await NacosGrpcFactory.CreateConfigServiceAsync(Options());
            namingService = await NacosGrpcFactory.CreateNamingServiceAsync(Options());
            return $"connected: configStatus={listenerService.GetServerStatus()}, namingStatus={namingService.GetServerStatus()}";
        });

        if (listenerService is null || publisherService is null || namingService is null)
        {
            return await FinishAsync(reportPath, runId, dataId, serviceName, exitCode: 1);
        }

        await using (listenerService)
        await using (publisherService)
        await using (namingService)
        {
            await RunAsync("config_publish_and_get", async () =>
            {
                var content = $"sinan.probe=1\nsinan.run={runId}\n";
                if (!await publisherService.PublishConfigAsync(dataId, Group, content, "properties"))
                {
                    throw new InvalidOperationException("publish returned false");
                }

                // Nacos propagates a publish asynchronously; measure how long a
                // read-after-write takes to converge instead of assuming immediate visibility.
                var sw = Stopwatch.StartNew();
                string? read = null;
                while (sw.Elapsed < TimeSpan.FromSeconds(10))
                {
                    read = await listenerService.GetConfigAsync(dataId, Group, 5000);
                    if (read == content)
                    {
                        break;
                    }

                    await Task.Delay(100);
                }

                if (read != content)
                {
                    throw new InvalidOperationException($"content mismatch after 10s, got '{read}'");
                }

                return $"published; read-after-write converged in {sw.ElapsedMilliseconds} ms ({content.Length} chars)";
            });

            await RunAsync("config_get_missing_returns_null", async () =>
            {
                var read = await listenerService.GetConfigAsync($"{dataId}-missing", Group, 5000);
                if (read is not null)
                {
                    throw new InvalidOperationException($"expected null, got '{read}'");
                }

                return "missing dataId returned null";
            });

            await RunAsync("config_listener_push", async () =>
            {
                await listenerService.AddListenerAsync(dataId, Group, configRecorder);
                await Task.Delay(500);
                var before = configRecorder.Snapshot().Count;

                var updated = $"sinan.probe=2\nsinan.run={runId}\n";
                var sw = Stopwatch.StartNew();
                if (!await publisherService.PublishConfigAsync(dataId, Group, updated, "properties"))
                {
                    throw new InvalidOperationException("publish returned false");
                }

                if (!await configRecorder.WaitForAsync(before + 1, TimeSpan.FromSeconds(25)))
                {
                    throw new InvalidOperationException(
                        $"no listener callback within 25s (events={configRecorder.Snapshot().Count}, baseline={before})");
                }

                var last = configRecorder.Snapshot()[^1];
                if (last.Info.Content != updated)
                {
                    throw new InvalidOperationException($"callback content mismatch, got '{last.Info.Content}'");
                }

                return $"push after publish in {sw.ElapsedMilliseconds} ms; md5={last.Info.Md5}; type={last.Info.Type}; totalEvents={configRecorder.Snapshot().Count}";
            });

            await RunAsync("config_delete_notify", async () =>
            {
                var before = configRecorder.Snapshot().Count;
                var sw = Stopwatch.StartNew();
                if (!await publisherService.RemoveConfigAsync(dataId, Group))
                {
                    throw new InvalidOperationException("remove returned false");
                }

                if (!await configRecorder.WaitForAsync(before + 1, TimeSpan.FromSeconds(25)))
                {
                    throw new InvalidOperationException($"no delete callback within 25s (events={configRecorder.Snapshot().Count})");
                }

                var last = configRecorder.Snapshot()[^1];
                var read = await listenerService.GetConfigAsync(dataId, Group, 5000);
                return $"delete callback in {sw.ElapsedMilliseconds} ms; callbackContent={last.Info.Content ?? "<null>"}; readAfterDelete={read ?? "<null>"}";
            });

            await RunAsync("naming_register_and_query", async () =>
            {
                var instance = NewInstance(18001);
                await namingService.RegisterInstanceAsync(serviceName, Group, instance);
                await Task.Delay(500);

                var all = await namingService.GetAllInstancesAsync(serviceName, Group, false);
                var match = all.FirstOrDefault(i => i.Port == 18001);
                if (match is null)
                {
                    throw new InvalidOperationException($"registered instance not found (count={all.Count})");
                }

                return $"instances={all.Count}; ephemeral={match.Ephemeral}; healthy={match.Healthy}; weight={match.Weight}; cluster={match.ClusterName}";
            });

            await RunAsync("naming_subscribe_push", async () =>
            {
                await namingService.SubscribeAsync(serviceName, Group, namingRecorder.Add);
                await Task.Delay(500);
                var before = namingRecorder.Snapshot().Count;

                var sw = Stopwatch.StartNew();
                await namingService.RegisterInstanceAsync(serviceName, Group, NewInstance(18002));

                if (!await namingRecorder.WaitForAsync(before + 1, TimeSpan.FromSeconds(25)))
                {
                    throw new InvalidOperationException(
                        $"no subscribe push within 25s (events={namingRecorder.Snapshot().Count}, baseline={before})");
                }

                var last = namingRecorder.Snapshot()[^1];
                return $"push in {sw.ElapsedMilliseconds} ms; instances={last.Event.Instances.Count}; added={last.Event.AddedInstances?.Count ?? 0}; ports=[{string.Join(",", last.Event.Instances.Select(i => i.Port))}]";
            });

            await RunAsync("naming_deregister_push", async () =>
            {
                var before = namingRecorder.Snapshot().Count;
                var sw = Stopwatch.StartNew();
                await namingService.DeregisterInstanceAsync(serviceName, Group, NewInstance(18001));

                if (!await namingRecorder.WaitForAsync(before + 1, TimeSpan.FromSeconds(25)))
                {
                    throw new InvalidOperationException($"no deregister push within 25s (events={namingRecorder.Snapshot().Count})");
                }

                var last = namingRecorder.Snapshot()[^1];
                if (last.Event.Instances.Any(i => i.Port == 18001))
                {
                    throw new InvalidOperationException("deregistered instance still present in pushed list");
                }

                return $"push in {sw.ElapsedMilliseconds} ms; instances={last.Event.Instances.Count}; removed={last.Event.RemovedInstances?.Count ?? 0}";
            });

            await RunInfoAsync("naming_persistent_on_ephemeral_service", async () =>
            {
                var instance = NewInstance(18003);
                instance.Ephemeral = false;
                try
                {
                    await namingService.RegisterInstanceAsync(serviceName, Group, instance);
                    return "server accepted a persistent instance on an ephemeral service (unexpected)";
                }
                catch (Exception ex)
                {
                    return $"rejected: {ex.GetType().Name}: {Truncate(ex.Message, 220)}";
                }
            });

            await RunAsync("naming_persistent_instance", async () =>
            {
                var instance = NewInstance(18003);
                instance.Ephemeral = false;
                await namingService.RegisterInstanceAsync(persistentServiceName, Group, instance);
                await Task.Delay(800);

                var all = await namingService.GetAllInstancesAsync(persistentServiceName, Group, false);
                var match = all.FirstOrDefault(i => i.Port == 18003);
                if (match is null)
                {
                    throw new InvalidOperationException($"persistent instance not found (count={all.Count})");
                }

                return $"persistent instance registered on '{persistentServiceName}'; ephemeral={match.Ephemeral}; healthy={match.Healthy}; totalInstances={all.Count}";
            });

            await RunAsync("http_client_config", async () =>
            {
                await using var httpConfig = new NacosFactory().CreateConfigService(Options());
                var httpDataId = $"{dataId}-http";
                var content = $"sinan.http=1\nsinan.run={runId}\n";

                if (!await httpConfig.PublishConfigAsync(httpDataId, Group, content, "properties"))
                {
                    throw new InvalidOperationException("http publish returned false");
                }

                var sw = Stopwatch.StartNew();
                string? read = null;
                while (sw.Elapsed < TimeSpan.FromSeconds(10))
                {
                    read = await httpConfig.GetConfigAsync(httpDataId, Group, 5000);
                    if (read == content)
                    {
                        break;
                    }

                    await Task.Delay(100);
                }

                if (read != content)
                {
                    throw new InvalidOperationException($"http content mismatch after 10s, got '{read}'");
                }

                string listenerBehaviour;
                try
                {
                    await httpConfig.AddListenerAsync(httpDataId, Group, new ConfigRecorder());
                    listenerBehaviour = "HTTP listener unexpectedly supported";
                }
                catch (Exception ex)
                {
                    listenerBehaviour = $"HTTP listener rejected: {ex.GetType().Name}: {Truncate(ex.Message, 160)}";
                }

                await httpConfig.RemoveConfigAsync(httpDataId, Group);
                return $"http publish+get converged in {sw.ElapsedMilliseconds} ms; {listenerBehaviour}";
            });

            await RunInfoAsync("grpc_connection_evidence", () => CollectServerEvidenceAsync());

            if (!string.IsNullOrWhiteSpace(restartContainer))
            {
                await RunAsync("reconnect_after_restart", () => ReconnectAfterRestartAsync(
                    restartContainer, publisherService, listenerService, namingService,
                    configRecorder, namingRecorder, dataId, serviceName, runId));
            }

            await RunAsync("cleanup", async () =>
            {
                // Cleanup is best-effort: a restarted server may already have dropped
                // ephemeral state, and that must not be reported as a compatibility failure.
                var notes = new List<string>();

                foreach (var port in new[] { 18001, 18002, 18004 })
                {
                    try
                    {
                        await namingService.DeregisterInstanceAsync(serviceName, Group, NewInstance(port));
                        notes.Add($"deregistered {port}");
                    }
                    catch (Exception ex)
                    {
                        notes.Add($"deregister {port} skipped ({ex.GetType().Name})");
                    }
                }

                try
                {
                    var persistent = NewInstance(18003);
                    persistent.Ephemeral = false;
                    await namingService.DeregisterInstanceAsync(persistentServiceName, Group, persistent);
                    notes.Add("deregistered persistent 18003");
                }
                catch (Exception ex)
                {
                    notes.Add($"deregister persistent skipped ({ex.GetType().Name})");
                }

                try
                {
                    await publisherService.RemoveConfigAsync(dataId, Group);
                    notes.Add("removed config");
                }
                catch (Exception ex)
                {
                    notes.Add($"remove config skipped ({ex.GetType().Name})");
                }

                try
                {
                    listenerService.RemoveListener(dataId, Group, configRecorder);
                    notes.Add("removed config listener");
                }
                catch (Exception ex)
                {
                    notes.Add($"remove listener skipped ({ex.GetType().Name})");
                }

                try
                {
                    await namingService.UnsubscribeAsync(serviceName, Group, namingRecorder.Add);
                    notes.Add("unsubscribed");
                }
                catch (Exception ex)
                {
                    notes.Add($"unsubscribe skipped ({ex.GetType().Name})");
                }

                return string.Join("; ", notes);
            });
        }

        return await FinishAsync(reportPath, runId, dataId, serviceName, exitCode: Results.Any(r => r.Status == "fail") ? 1 : 0);
    }

    private static NacosClientOptions Options(string? username = null, string? password = null) => new()
    {
        ServerAddresses = _server,
        ConsoleAddresses = _console,
        GrpcPortOffset = 1000,
        Username = username ?? _username,
        Password = password ?? _password,
        Namespace = _namespace,
        DefaultTimeout = 5000,
        LongPollTimeout = 30000,
        EnableGrpc = true
    };

    private static NacosClientOptions AnonymousOptions() => new()
    {
        ServerAddresses = _server,
        ConsoleAddresses = _console,
        GrpcPortOffset = 1000,
        Namespace = _namespace,
        DefaultTimeout = 5000,
        LongPollTimeout = 30000,
        EnableGrpc = true
    };

    private static Instance NewInstance(int port) => new()
    {
        Ip = "127.0.0.1",
        Port = port,
        Weight = 1.0,
        Healthy = true,
        Enabled = true,
        Ephemeral = true,
        ClusterName = "DEFAULT",
        Metadata = new Dictionary<string, string> { ["probe"] = "sinan" }
    };

    private static async Task<string> CollectServerEvidenceAsync()
    {
        var token = await LoginAsync();
        var details = new List<string> { $"loginTokenAcquired={!string.IsNullOrEmpty(token)}" };

        foreach (var path in new[]
                 {
                     "/nacos/v3/admin/core/cluster/node/list",
                     "/nacos/v3/client/cs/config?dataId=sinan-probe-evidence&groupName=DEFAULT_GROUP&namespaceId=public",
                     "/nacos/actuator/prometheus"
                 })
        {
            var url = $"http://{_server}{path}{(path.Contains('?') ? "&" : "?")}accessToken={token}";
            try
            {
                using var response = await Http.GetAsync(url);
                var body = await response.Content.ReadAsStringAsync();
                if (path.Contains("prometheus", StringComparison.Ordinal))
                {
                    var interesting = body
                        .Split('\n')
                        .Where(line => line.Contains("connection", StringComparison.OrdinalIgnoreCase)
                                       || line.Contains("grpc", StringComparison.OrdinalIgnoreCase))
                        .Take(8)
                        .Select(line => Truncate(line.Trim(), 120));

                    details.Add($"{path} -> {(int)response.StatusCode} metrics=[{string.Join(" ;; ", interesting)}]");
                }
                else
                {
                    details.Add($"{path} -> {(int)response.StatusCode} {Truncate(body, 200)}");
                }
            }
            catch (Exception ex)
            {
                details.Add($"{path} -> ERROR {ex.GetType().Name}: {Truncate(ex.Message, 120)}");
            }
        }

        return string.Join(" | ", details);
    }

    private static async Task<string?> LoginAsync()
    {
        try
        {
            using var response = await Http.PostAsync(
                $"http://{_server}/nacos/v3/auth/user/login",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["username"] = _username,
                    ["password"] = _password
                }));

            var body = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("accessToken", out var token) ? token.GetString() : null;
        }
        catch
        {
            return null;
        }
    }

    private static async Task<string> ReconnectAfterRestartAsync(
        string container,
        IConfigService publisher,
        IConfigService listener,
        INamingService naming,
        ConfigRecorder configRecorder,
        NamingRecorder namingRecorder,
        string dataId,
        string serviceName,
        string runId)
    {
        var process = Process.Start(new ProcessStartInfo("docker", $"restart {container}")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true
        }) ?? throw new InvalidOperationException("failed to start docker restart");

        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"docker restart failed: {await process.StandardError.ReadToEndAsync()}");
        }

        var ready = await WaitForReadinessAsync(TimeSpan.FromSeconds(240));
        if (!ready)
        {
            throw new InvalidOperationException("server did not become ready within 240s after restart");
        }

        var configBefore = configRecorder.Snapshot().Count;
        var namingBefore = namingRecorder.Snapshot().Count;

        var sw = Stopwatch.StartNew();
        var content = $"sinan.probe=3\nsinan.run={runId}\n";
        if (!await publisher.PublishConfigAsync(dataId, Group, content, "properties"))
        {
            throw new InvalidOperationException("publish after restart returned false");
        }

        if (!await configRecorder.WaitForAsync(configBefore + 1, TimeSpan.FromSeconds(90)))
        {
            throw new InvalidOperationException(
                $"config listener did not recover within 90s (events={configRecorder.Snapshot().Count}, baseline={configBefore})");
        }

        var configRecoveryMs = sw.ElapsedMilliseconds;

        sw.Restart();
        await naming.RegisterInstanceAsync(serviceName, Group, NewInstance(18004));
        if (!await namingRecorder.WaitForAsync(namingBefore + 1, TimeSpan.FromSeconds(90)))
        {
            throw new InvalidOperationException(
                $"naming subscription did not recover within 90s (events={namingRecorder.Snapshot().Count}, baseline={namingBefore})");
        }

        return $"server ready after restart; config listener recovered in {configRecoveryMs} ms; naming subscription recovered in {sw.ElapsedMilliseconds} ms";
    }

    private static async Task<bool> WaitForReadinessAsync(TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            try
            {
                using var response = await Http.GetAsync($"http://{_console}/v3/console/health/readiness");
                if (response.IsSuccessStatusCode)
                {
                    return true;
                }
            }
            catch
            {
                // server still starting
            }

            await Task.Delay(2000);
        }

        return false;
    }

    private static string EnvironmentInfo()
    {
        var assembly = typeof(NacosClientOptions).Assembly;
        var packageTfm = assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName ?? "unknown";
        var packageVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                             ?? assembly.GetName().Version?.ToString()
                             ?? "unknown";
        var probeTfm = Assembly.GetEntryAssembly()?.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName ?? "unknown";

        return $"runtime={RuntimeInformation.FrameworkDescription}; os={RuntimeInformation.OSDescription}; " +
               $"sdk={assembly.GetName().Name} {packageVersion}; sdkAssetTFM={packageTfm}; probeTFM={probeTfm}";
    }

    private static async Task<int> FinishAsync(string reportPath, string runId, string dataId, string serviceName, int exitCode)
    {
        var report = new
        {
            probe = "rednb-nacos",
            generatedAtUtc = DateTimeOffset.UtcNow,
            runId,
            dataId,
            serviceName,
            nacos = new
            {
                image = "nacos/nacos-server:v3.3.1",
                digest = "sha256:f37c5f42e99156229e765d9881c12f41af6d6bbf0a61b1ff69357658879c1cd8",
                gitTag = "3.3.1",
                commit = "a82b95acd29f0a69c6701b4c7d9e68d423c58458",
                server = _server,
                console = _console,
                authEnabled = true
            },
            sdk = new
            {
                packages = "RedNb.Nacos / RedNb.Nacos.Grpc / RedNb.Nacos.Http 2.3.0",
                gitTag = "v2.3.0",
                commit = "124c2a24bfe98de09fc3cb00a857b682ef491f94"
            },
            summary = new
            {
                pass = Results.Count(r => r.Status == "pass"),
                fail = Results.Count(r => r.Status == "fail"),
                info = Results.Count(r => r.Status == "info")
            },
            results = Results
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

    private static async Task RunExpectFailureAsync(string name, Func<Task<string>> body)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var detail = await body();
            Record(name, "fail", sw.Elapsed.TotalMilliseconds, $"expected rejection but succeeded: {detail}", null);
        }
        catch (Exception ex)
        {
            Record(name, "pass", sw.Elapsed.TotalMilliseconds, "rejected as expected",
                Truncate($"{ex.GetType().Name}: {ex.Message}", 400));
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
            Record(name, "info", sw.Elapsed.TotalMilliseconds, $"collection failed: {ex.GetType().Name}",
                Truncate(ex.Message, 300));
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

    private sealed class ConfigRecorder : IConfigChangeListener
    {
        private readonly object _gate = new();
        private readonly List<(DateTimeOffset At, ConfigInfo Info)> _events = new();

        public void OnReceiveConfigInfo(ConfigInfo configInfo)
        {
            lock (_gate)
            {
                _events.Add((DateTimeOffset.UtcNow, configInfo));
            }
        }

        public List<(DateTimeOffset At, ConfigInfo Info)> Snapshot()
        {
            lock (_gate)
            {
                return _events.ToList();
            }
        }

        public async Task<bool> WaitForAsync(int count, TimeSpan timeout)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < timeout)
            {
                lock (_gate)
                {
                    if (_events.Count >= count)
                    {
                        return true;
                    }
                }

                await Task.Delay(50);
            }

            lock (_gate)
            {
                return _events.Count >= count;
            }
        }
    }

    private sealed class NamingRecorder
    {
        private readonly object _gate = new();
        private readonly List<(DateTimeOffset At, IInstancesChangeEvent Event)> _events = new();

        public void Add(IInstancesChangeEvent changeEvent)
        {
            lock (_gate)
            {
                _events.Add((DateTimeOffset.UtcNow, changeEvent));
            }
        }

        public List<(DateTimeOffset At, IInstancesChangeEvent Event)> Snapshot()
        {
            lock (_gate)
            {
                return _events.ToList();
            }
        }

        public async Task<bool> WaitForAsync(int count, TimeSpan timeout)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < timeout)
            {
                lock (_gate)
                {
                    if (_events.Count >= count)
                    {
                        return true;
                    }
                }

                await Task.Delay(50);
            }

            lock (_gate)
            {
                return _events.Count >= count;
            }
        }
    }
}
