using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RedNb.Nacos;
using RedNb.Nacos.Grpc;
using RedNb.Nacos.Naming;
using SiNan.WebApi;

namespace SiNan.LoadTests;

/// <summary>
/// Executes the eight 12.6 load scenarios against a real in-process SiNan host,
/// PostgreSQL and Redis, and writes the measured baseline to Markdown.
///
/// CPU, memory and GC are process-wide (host + load generators in one process),
/// so they are conservative upper bounds for the server alone. Rate limiting and
/// OTLP export are disabled so the baseline measures platform capacity rather
/// than configured guardrails or external collector latency.
/// </summary>
public static class Program
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<int> Main(string[] args)
    {
        var options = LoadTestOptions.Parse(args);
        var databaseName = $"sinan_load_{Guid.NewGuid():n}";
        var adminBuilder = new NpgsqlConnectionStringBuilder(options.PostgresConnectionString) { Database = "postgres" };
        await using (var admin = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await admin.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin);
            await command.ExecuteNonQueryAsync();
        }

        var builder = new NpgsqlConnectionStringBuilder(options.PostgresConnectionString) { Database = databaseName };
        var (httpPort, grpcPort) = FindPortPair();
        var baseUrl = $"http://127.0.0.1:{httpPort}";

        var app = SiNanWebHost.Build(
            [],
            configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["urls"] = baseUrl,
                ["Infrastructure:Database:Enabled"] = "true",
                ["Infrastructure:Database:ConnectionString"] = builder.ConnectionString,
                ["Infrastructure:Database:MigrateOnStartup"] = "true",
                ["Infrastructure:Redis:Enabled"] = "true",
                ["Infrastructure:Redis:ConnectionString"] = options.RedisConnectionString,
                ["Infrastructure:Outbox:Enabled"] = "true",
                ["Jwt:Issuer"] = "sinan-load",
                ["Jwt:Audience"] = "sinan-load",
                ["Jwt:SigningKey"] = "load-tests-signing-key-0123456789abcdef",
                ["RateLimiting:Enabled"] = "true",
                ["RateLimiting:AuthPermitLimit"] = "1000",
                ["RateLimiting:CompatibilityPermitLimit"] = "1000000",
                ["RateLimiting:ConcurrencyLimit"] = "4000",
                ["Observability:TracingEnabled"] = "false",
                ["Observability:MetricsEnabled"] = "false",
                ["Observability:LogsEnabled"] = "false",
                ["Observability:OtlpEndpoint"] = string.Empty,
                ["Apollo:LongPollingTimeoutSeconds"] = "2",
                ["Apollo:MaxLongPollingRequests"] = "4000",
                ["Nacos:MaxConnections"] = "4000",
                ["Registry:EphemeralInstanceTtlSeconds"] = "120",
                ["Serilog:MinimumLevel:Default"] = "Warning"
            }),
            hostBuilder => hostBuilder.Services.Configure<KestrelServerOptions>(kestrel =>
            {
                kestrel.ListenLocalhost(httpPort, listen => listen.Protocols = HttpProtocols.Http1AndHttp2);
                kestrel.ListenLocalhost(grpcPort, listen => listen.Protocols = HttpProtocols.Http2);
            }));

        using var http = new HttpClient(
            new SocketsHttpHandler
            {
                MaxConnectionsPerServer = 512,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            })
        {
            BaseAddress = new Uri(baseUrl),
            Timeout = TimeSpan.FromSeconds(30)
        };

        await app.StartAsync();
        await using var sampler = new MetricsSampler(builder.ConnectionString, options.RedisConnectionString);
        Fixtures? fixtures = null;

        try
        {
            var token = await BootstrapAsync(http);
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var setup = await CreateFixturesAsync(http, httpPort);
            var results = new List<ScenarioResult>();

            async Task MeasureAsync(string name, Func<CancellationToken, Task<bool>> operation)
            {
                if (!options.Include(name))
                {
                    return;
                }

                var result = await ScenarioRunner.RunAsync(
                    name,
                    options.Users,
                    options.WarmupSeconds,
                    options.DurationSeconds,
                    (_, ct) => operation(ct));
                results.Add(result);
                Console.WriteLine($"{name,-26} QPS={result.Qps,8:F1}  P50={result.P50Ms,7:F2}ms  P95={result.P95Ms,7:F2}ms  P99={result.P99Ms,8:F2}ms  err={result.ErrorRate * 100,6:F2}%");
            }

            Console.WriteLine($"SiNan load baseline | users={options.Users} warmup={options.WarmupSeconds}s duration={options.DurationSeconds}s");
            Console.WriteLine($"CPU cores={Environment.ProcessorCount} | DB={databaseName} | Redis={options.RedisConnectionString}");

            var publishSequence = 0L;
            var currentVersion = setup.InitialVersion;

            await MeasureAsync("Config Fetch", async ct =>
            {
                var response = await http.GetAsync($"/configs/{setup.AppId}/default/application", ct);
                return response.StatusCode == HttpStatusCode.OK;
            });

            await MeasureAsync("Config Long Polling", async ct =>
            {
                var notifications = Uri.EscapeDataString(
                    $$"""[{"namespaceName":"application","notificationId":{{Interlocked.Read(ref currentVersion)}}}]""");
                var response = await http.GetAsync(
                    $"/notifications/v2?appId={setup.AppId}&cluster=default&notifications={notifications}", ct);
                return response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotModified;
            });

            await MeasureAsync("Config Publish", async ct =>
            {
                var sequence = Interlocked.Increment(ref publishSequence);
                var put = await http.PutAsJsonAsync(
                    $"/api/v1/config/scopes/{setup.ConfigScopeId}/items/loadKey",
                    new { value = sequence.ToString(), type = "String", comment = "load" },
                    Json,
                    ct);
                if (!put.IsSuccessStatusCode)
                {
                    return false;
                }

                var publish = await http.PostAsJsonAsync(
                    $"/api/v1/config/scopes/{setup.ConfigScopeId}/publish",
                    new { name = $"load-{sequence}", comment = "load" },
                    Json,
                    ct);
                if (publish.IsSuccessStatusCode)
                {
                    using var document = JsonDocument.Parse(await publish.Content.ReadAsStringAsync(ct));
                    if (document.RootElement.TryGetProperty("version", out var version))
                    {
                        Interlocked.Exchange(ref currentVersion, version.GetInt64());
                    }
                }

                return publish.IsSuccessStatusCode;
            });

            await MeasureAsync("Naming Register", async ct =>
            {
                var response = await http.PostAsJsonAsync(
                    $"/api/v1/registry/services/{setup.ServiceId}/instances",
                    new RegisterBody("127.0.0.1", 20000 + Random.Shared.Next(0, 1000)),
                    Json,
                    ct);
                return response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK;
            });

            await MeasureAsync("Naming Heartbeat", async ct =>
            {
                var response = await http.PostAsync(
                    $"/api/v1/registry/services/{setup.ServiceId}/instances/heartbeat?ip=127.0.0.1&port=19000",
                    new StringContent(string.Empty),
                    ct);
                return response.StatusCode == HttpStatusCode.OK;
            });

            await MeasureAsync("Naming Discovery", async ct =>
            {
                var response = await http.GetAsync($"/api/v1/registry/services/{setup.ServiceId}/discovery", ct);
                return response.StatusCode == HttpStatusCode.OK;
            });

            if (options.Include("Naming Subscription"))
            {
                var subscriptionResult = await RunNamingSubscriptionScenarioAsync(setup, options);
                results.Add(subscriptionResult);
                Console.WriteLine($"{"Naming Subscription",-26} QPS={subscriptionResult.Qps,8:F1}  P50={subscriptionResult.P50Ms,7:F2}ms  P95={subscriptionResult.P95Ms,7:F2}ms  P99={subscriptionResult.P99Ms,8:F2}ms  err={subscriptionResult.ErrorRate * 100,6:F2}%");
            }

            if (options.Include("Instance Change Push"))
            {
                var pushResult = await RunInstanceChangePushScenarioAsync(http, setup, options);
                results.Add(pushResult);
                Console.WriteLine($"{"Instance Change Push",-26} QPS={pushResult.Qps,8:F1}  P50={pushResult.P50Ms,7:F2}ms  P95={pushResult.P95Ms,7:F2}ms  P99={pushResult.P99Ms,8:F2}ms  err={pushResult.ErrorRate * 100,6:F2}%");
            }

            var environment = sampler.Summarize();
            var report = ReportWriter.Render(options, results, environment, setup.CompletedSubscriptions);
            var reportPath = options.ReportPath ?? Path.Combine(Directory.GetCurrentDirectory(), "load-test-baseline.md");
            await File.WriteAllTextAsync(reportPath, report);
            Console.WriteLine($"Report written to {reportPath}");
            return results.All(r => r.ErrorRate < 0.05) ? 0 : 1;
        }
        finally
        {
            if (fixtures is not null)
            {
                foreach (var subscription in fixtures.Subscriptions)
                {
                    try
                    {
                        await subscription.Naming.UnsubscribeAsync(
                            subscription.ServiceName,
                            "DEFAULT_GROUP",
                            subscription.Callback,
                            CancellationToken.None);
                        await subscription.Naming.DisposeAsync();
                    }
                    catch
                    {
                        await subscription.Naming.DisposeAsync();
                    }
                }
            }

            await app.StopAsync();
            await app.DisposeAsync();

            try
            {
                await using var admin = new NpgsqlConnection(adminBuilder.ConnectionString);
                await admin.OpenAsync();
                await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)", admin);
                await command.ExecuteNonQueryAsync();
            }
            catch
            {
            }
        }
    }

    private static async Task<string> BootstrapAsync(HttpClient http)
    {
        // The Nacos bootstrap creates the first global administrator ("nacos"),
        // which is then used for both management and protocol API calls.
        var bootstrap = await http.PostAsync(
            "/nacos/v3/auth/user/admin",
            new FormUrlEncodedContent([new KeyValuePair<string, string>("password", "nacos")]));
        AssertStatus(bootstrap, HttpStatusCode.OK);

        var login = await http.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { username = "nacos", password = "nacos" });
        AssertStatus(login, HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("accessToken").GetString()!;
    }

    private static async Task<Fixtures> CreateFixturesAsync(HttpClient http, int httpPort)
    {
        var suffix = Guid.NewGuid().ToString("n")[..10];
        var appId = $"load-{suffix}";

        var scope = await http.PostAsJsonAsync(
            "/api/v1/config/scopes/apollo",
            new { appId, environment = "DEV", cluster = "default", @namespace = "application", format = "Properties", isPublic = true },
            Json);
        AssertStatus(scope, HttpStatusCode.Created);
        using var scopeDocument = JsonDocument.Parse(await scope.Content.ReadAsStringAsync());
        var configScopeId = scopeDocument.RootElement.GetProperty("scopeId").GetGuid();

        var item = await http.PutAsJsonAsync(
            $"/api/v1/config/scopes/{configScopeId}/items/loadKey",
            new { value = "0", type = "String", comment = "load" },
            Json);
        AssertStatus(item, HttpStatusCode.OK);

        var publish = await http.PostAsJsonAsync(
            $"/api/v1/config/scopes/{configScopeId}/publish",
            new { name = "initial", comment = "load" },
            Json);
        AssertStatus(publish, HttpStatusCode.OK);
        using var publishDocument = JsonDocument.Parse(await publish.Content.ReadAsStringAsync());
        var initialVersion = publishDocument.RootElement.GetProperty("version").GetInt64();

        var service = await http.PostAsJsonAsync(
            "/api/v1/registry/services",
            new { namespaceId = "public", groupName = "DEFAULT_GROUP", serviceName = $"load-service-{suffix}", isEphemeral = true },
            Json);
        AssertStatus(service, HttpStatusCode.Created);
        using var serviceDocument = JsonDocument.Parse(await service.Content.ReadAsStringAsync());
        var serviceId = serviceDocument.RootElement.GetProperty("id").GetGuid();

        var instance = await http.PostAsJsonAsync(
            $"/api/v1/registry/services/{serviceId}/instances",
            new RegisterBody("127.0.0.1", 19000),
            Json);
        AssertStatus(instance, HttpStatusCode.Created);

        // Nacos gRPC naming service used for subscription and push scenarios.
        var options = new NacosClientOptions
        {
            ServerAddresses = $"127.0.0.1:{httpPort}",
            Namespace = string.Empty,
            Username = "nacos",
            Password = "nacos",
            GrpcPortOffset = 1000,
            DefaultTimeout = 10_000,
            LongPollTimeout = 10_000
        };

        var subscriptions = new Subscription[16];
        for (var index = 0; index < subscriptions.Length; index++)
        {
            var naming = await NacosGrpcFactory.CreateNamingServiceAsync(options);
            var serviceName = $"load-sub-{suffix}-{index}";
            var create = await http.PostAsJsonAsync(
                "/api/v1/registry/services",
                new { namespaceId = "public", groupName = "DEFAULT_GROUP", serviceName, isEphemeral = true },
                Json);
            AssertStatus(create, HttpStatusCode.Created);
            subscriptions[index] = new Subscription(naming, serviceName, _ => { });
        }

        var pushServiceName = $"load-push-{suffix}";
        var pushServiceResponse = await http.PostAsJsonAsync(
            "/api/v1/registry/services",
            new { namespaceId = "public", groupName = "DEFAULT_GROUP", serviceName = pushServiceName, isEphemeral = true },
            Json);
        AssertStatus(pushServiceResponse, HttpStatusCode.Created);
        using var pushServiceDocument = JsonDocument.Parse(await pushServiceResponse.Content.ReadAsStringAsync());
        var pushServiceId = pushServiceDocument.RootElement.GetProperty("id").GetGuid();

        return new Fixtures(
            http,
            options,
            appId,
            configScopeId,
            initialVersion,
            serviceId,
            subscriptions,
            pushServiceName,
            pushServiceId);
    }

    private static async Task<ScenarioResult> RunNamingSubscriptionScenarioAsync(Fixtures setup, LoadTestOptions options)
    {
        var target = Math.Max(options.Users, setup.Subscriptions.Length);
        var latencies = new List<double>();
        var failures = 0L;
        var totalSeconds = options.WarmupSeconds + options.DurationSeconds;

        // Warm-up subscriptions are established first, then measured subscriptions
        // run concurrently so QPS reflects real gRPC subscription setup cost.
        for (var i = 0; i < setup.Subscriptions.Length; i++)
        {
            var warmed = setup.Subscriptions[i];
            await warmed.Naming.SubscribeAsync(warmed.ServiceName, "DEFAULT_GROUP", _ => { }, CancellationToken.None);
            warmed.Registered = true;
        }

        var stopwatch = Stopwatch.StartNew();
        var measured = Enumerable.Range(0, target).Select(index => Task.Run(async () =>
        {
            var suffix = $"{Guid.NewGuid():n}";
            var serviceName = $"load-sub-measured-{suffix}";
            using var response = await setup.Http.PostAsJsonAsync(
                "/api/v1/registry/services",
                new { namespaceId = "public", groupName = "DEFAULT_GROUP", serviceName, isEphemeral = true },
                Json);
            if (!response.IsSuccessStatusCode)
            {
                Interlocked.Increment(ref failures);
                return;
            }

            var sw = Stopwatch.StartNew();
            try
            {
                await setup.Subscriptions[index % setup.Subscriptions.Length].Naming.SubscribeAsync(
                    serviceName,
                    "DEFAULT_GROUP",
                    _ => { },
                    CancellationToken.None);
                lock (latencies)
                {
                    latencies.Add(sw.Elapsed.TotalMilliseconds);
                }
            }
            catch (Exception)
            {
                Interlocked.Increment(ref failures);
            }
        })).ToArray();

        await Task.WhenAll(measured);
        stopwatch.Stop();
        latencies.Sort();
        var elapsed = Math.Max(stopwatch.Elapsed.TotalSeconds, 0.001);
        Interlocked.Exchange(ref setup.CompletedSubscriptions, target - failures);

        return new ScenarioResult(
            "Naming Subscription",
            target,
            elapsed,
            target,
            target - failures,
            failures,
            target / elapsed,
            failures / (double)target,
            Percentile(latencies, 0.50),
            Percentile(latencies, 0.95),
            Percentile(latencies, 0.99));
    }

    private static async Task<ScenarioResult> RunInstanceChangePushScenarioAsync(
        HttpClient http,
        Fixtures setup,
        LoadTestOptions options)
    {
        var observer = await NacosGrpcFactory.CreateNamingServiceAsync(setup.NacosOptions);
        await using (observer)
        {
            long pendingSince = 0;
            var deliveries = 0L;
            var latencies = new List<double>();
            var producerDuration = TimeSpan.FromSeconds(options.WarmupSeconds + options.DurationSeconds);

            await observer.SubscribeAsync(setup.PushServiceName, "DEFAULT_GROUP", _ =>
            {
                var sent = Interlocked.Exchange(ref pendingSince, 0);
                if (sent == 0)
                {
                    return;
                }

                Interlocked.Increment(ref deliveries);
                var latency = (Stopwatch.GetTimestamp() - sent) * 1000.0 / Stopwatch.Frequency;
                lock (latencies)
                {
                    latencies.Add(latency);
                }
            }, CancellationToken.None);

            await Task.Delay(300);

            var stopwatch = Stopwatch.StartNew();
            using var cts = new CancellationTokenSource(producerDuration);
            var registers = 0L;
            var failedRegisters = 0L;
            var sequence = 0L;

            while (!cts.IsCancellationRequested)
            {
                var next = Interlocked.Increment(ref sequence);
                try
                {
                    var previousPort = (int)(21000 + ((next - 1) % 2));
                    var currentPort = (int)(21000 + (next % 2));
                    using var remove = await http.DeleteAsync(
                        $"/api/v1/registry/services/{setup.PushServiceId}/instances?ip=127.0.0.1&port={previousPort}",
                        cts.Token);
                    Interlocked.Exchange(ref pendingSince, Stopwatch.GetTimestamp());
                    using var response = await http.PostAsJsonAsync(
                        $"/api/v1/registry/services/{setup.PushServiceId}/instances",
                        new RegisterBody("127.0.0.1", currentPort),
                        Json,
                        cts.Token);
                    if (remove.IsSuccessStatusCode && response.IsSuccessStatusCode)
                    {
                        Interlocked.Increment(ref registers);
                    }
                    else
                    {
                        Interlocked.Increment(ref failedRegisters);
                    }
                }
                catch (OperationCanceledException) when (cts.IsCancellationRequested)
                {
                    break;
                }

                try
                {
                    await Task.Delay(100, cts.Token);
                }
                catch (OperationCanceledException) when (cts.IsCancellationRequested)
                {
                    break;
                }
            }

            stopwatch.Stop();
            latencies.Sort();
            var elapsed = Math.Max(stopwatch.Elapsed.TotalSeconds, 0.001);
            var missed = Math.Max(0, registers - deliveries);

            return new ScenarioResult(
                "Instance Change Push",
                1,
                elapsed,
                registers,
                (int)Math.Min(registers, deliveries),
                (int)(failedRegisters + missed),
                deliveries / elapsed,
                (failedRegisters + missed) / (double)Math.Max(1, registers),
                Percentile(latencies, 0.50),
                Percentile(latencies, 0.95),
                Percentile(latencies, 0.99));
        }
    }

    private static double Percentile(List<double> sorted, double fraction)
    {
        if (sorted.Count == 0)
        {
            return 0;
        }

        var index = (int)Math.Ceiling(fraction * sorted.Count) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
    }

    private static void AssertStatus(HttpResponseMessage response, params HttpStatusCode[] allowed)
    {
        if (!allowed.Contains(response.StatusCode))
        {
            throw new InvalidOperationException(
                $"Setup request failed: {response.StatusCode} {response.RequestMessage?.RequestUri} {response.Content.ReadAsStringAsync().Result}");
        }
    }

    private static (int Http, int Grpc) FindPortPair()
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var httpPort = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            var grpcPort = httpPort + 1000;
            try
            {
                using var grpcListener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, grpcPort);
                grpcListener.Start();
                return (httpPort, grpcPort);
            }
            catch (System.Net.Sockets.SocketException)
            {
            }
        }

        throw new InvalidOperationException("Could not find a free HTTP/gRPC port pair.");
    }

    private sealed record RegisterBody(string Ip, int Port);

    private sealed class Subscription(INamingService naming, string serviceName, Action<IInstancesChangeEvent> callback)
    {
        public INamingService Naming { get; } = naming;
        public string ServiceName { get; } = serviceName;
        public Action<IInstancesChangeEvent> Callback { get; } = callback;
        public bool Registered { get; set; }
    }

    private sealed record Fixtures(
        HttpClient Http,
        NacosClientOptions NacosOptions,
        string AppId,
        Guid ConfigScopeId,
        long InitialVersion,
        Guid ServiceId,
        Subscription[] Subscriptions,
        string PushServiceName,
        Guid PushServiceId)
    {
        public long CompletedSubscriptions;
    }
}
