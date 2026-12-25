using System.Diagnostics;

namespace SiNan.LoadTests;

public sealed record ScenarioResult(
    string Name,
    int Users,
    double DurationSeconds,
    long Requests,
    long Successful,
    long Failed,
    double Qps,
    double ErrorRate,
    double P50Ms,
    double P95Ms,
    double P99Ms)
{
    public string ToMarkdownRow() =>
        $"| {Name} | {Users} | {DurationSeconds:F2} | {Qps:F1} | {P50Ms:F2} | {P95Ms:F2} | {P99Ms:F2} | {ErrorRate * 100:F2}% | {Failed} |";
}

public static class ScenarioRunner
{
    public static async Task<ScenarioResult> RunAsync(
        string name,
        int users,
        int warmupSeconds,
        int durationSeconds,
        Func<int, CancellationToken, Task<bool>> operation,
        CancellationToken cancellationToken = default)
    {
        if (warmupSeconds > 0)
        {
            await ExecuteAsync(users, TimeSpan.FromSeconds(warmupSeconds), operation, cancellationToken);
        }

        var measured = await ExecuteAsync(users, TimeSpan.FromSeconds(durationSeconds), operation, cancellationToken);
        var latencies = measured.Latencies;
        latencies.Sort();

        var elapsed = measured.Elapsed.TotalSeconds;
        var total = measured.Successful + measured.Failed;

        return new ScenarioResult(
            name,
            users,
            elapsed,
            total,
            measured.Successful,
            measured.Failed,
            total / elapsed,
            total == 0 ? 1 : measured.Failed / (double)total,
            Percentile(latencies, 0.50),
            Percentile(latencies, 0.95),
            Percentile(latencies, 0.99));
    }

    private static async Task<ExecutionResult> ExecuteAsync(
        int users,
        TimeSpan duration,
        Func<int, CancellationToken, Task<bool>> operation,
        CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(duration);

        var latencies = new List<double>();
        var successful = 0L;
        var failed = 0L;
        var start = Stopwatch.StartNew();

        var tasks = Enumerable.Range(0, users).Select(async user =>
        {
            var localLatencies = new List<double>();
            var localSuccess = 0L;
            var localFailed = 0L;

            while (!cts.IsCancellationRequested)
            {
                var sw = Stopwatch.StartNew();
                bool ok;
                try
                {
                    ok = await operation(user, cts.Token);
                }
                catch (Exception) when (!cts.IsCancellationRequested)
                {
                    ok = false;
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                sw.Stop();
                localLatencies.Add(sw.Elapsed.TotalMilliseconds);
                if (ok)
                {
                    localSuccess++;
                }
                else
                {
                    localFailed++;
                }
            }

            lock (latencies)
            {
                latencies.AddRange(localLatencies);
                successful += localSuccess;
                failed += localFailed;
            }
        }).ToArray();

        await Task.WhenAll(tasks);
        start.Stop();
        return new ExecutionResult(start.Elapsed, latencies, successful, failed);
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

    private sealed record ExecutionResult(
        TimeSpan Elapsed,
        List<double> Latencies,
        long Successful,
        long Failed);
}
