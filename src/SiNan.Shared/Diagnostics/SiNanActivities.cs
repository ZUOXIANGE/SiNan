using System.Diagnostics;
using SiNan.Shared.Results;

namespace SiNan.Shared.Diagnostics;

/// <summary>
/// Activity source for platform operations. The tracer provider subscribes to
/// <see cref="SourceName"/>; without a subscriber StartActivity returns null and
/// every helper here is a no-op, so instrumentation costs nothing when tracing
/// is switched off.
/// </summary>
public static class SiNanActivities
{
    public const string SourceName = "SiNan.Platform";

    public static readonly ActivitySource Source = new(SourceName, "1.0.0");

    /// <summary>Starts an internal span for a platform operation.</summary>
    public static Activity? Start(string name) => Source.StartActivity(name, ActivityKind.Internal);

    /// <summary>Starts a span for a server side protocol operation.</summary>
    public static Activity? StartServer(string name) => Source.StartActivity(name, ActivityKind.Server);

    /// <summary>Starts a span for a producer operation such as a push.</summary>
    public static Activity? StartProducer(string name) => Source.StartActivity(name, ActivityKind.Producer);

    /// <summary>Adds a tag; a null activity makes this a no-op.</summary>
    public static Activity? Tag(this Activity? activity, string key, object? value)
    {
        activity?.SetTag(key, value);
        return activity;
    }

    /// <summary>Records an event on the span.</summary>
    public static Activity? Event(this Activity? activity, string name, params (string Key, object? Value)[] tags)
    {
        if (activity is null)
        {
            return null;
        }

        if (tags.Length == 0)
        {
            activity.AddEvent(new ActivityEvent(name));
            return activity;
        }

        var attributes = new ActivityTagsCollection();

        foreach (var (key, value) in tags)
        {
            attributes[key] = value;
        }

        activity.AddEvent(new ActivityEvent(name, tags: attributes));
        return activity;
    }

    /// <summary>
    /// Marks the span as successful or failed. The OpenTelemetry specification
    /// leaves a span unset when nothing went wrong, which makes a successful
    /// operation indistinguishable from a span that never finished, so the
    /// platform sets an explicit status.
    /// </summary>
    public static Activity? Outcome(this Activity? activity, bool success, string? error = null)
    {
        if (activity is null)
        {
            return null;
        }

        activity.SetStatus(success ? ActivityStatusCode.Ok : ActivityStatusCode.Error, error);
        return activity;
    }

    /// <summary>
    /// Runs an operation that returns a value and records its outcome on a span.
    /// </summary>
    public static async Task<T> TraceAsync<T>(
        string name,
        Func<Task<T>> run,
        params (string Key, object? Value)[] tags)
    {
        using var activity = Start(name);
        SetTags(activity, tags);

        try
        {
            return await run();
        }
        catch (Exception exception)
        {
            activity.Outcome(false, exception.Message);
            throw;
        }
    }

    /// <summary>
    /// Runs an operation that returns a <see cref="Result{T}"/> and records the
    /// outcome, so a business failure shows up as an error span.
    /// </summary>
    public static async Task<Result<T>> TraceResultAsync<T>(
        string name,
        Func<Task<Result<T>>> run,
        params (string Key, object? Value)[] tags)
    {
        using var activity = Start(name);
        SetTags(activity, tags);

        try
        {
            var result = await run();
            activity.Outcome(result.IsSuccess, result.IsSuccess ? null : result.Error.Message);
            return result;
        }
        catch (Exception exception)
        {
            activity.Outcome(false, exception.Message);
            throw;
        }
    }

    /// <summary>Runs an operation that returns a plain <see cref="Result"/>.</summary>
    public static async Task<Result> TraceResultAsync(
        string name,
        Func<Task<Result>> run,
        params (string Key, object? Value)[] tags)
    {
        using var activity = Start(name);
        SetTags(activity, tags);

        try
        {
            var result = await run();
            activity.Outcome(result.IsSuccess, result.IsSuccess ? null : result.Error.Message);
            return result;
        }
        catch (Exception exception)
        {
            activity.Outcome(false, exception.Message);
            throw;
        }
    }

    private static void SetTags(Activity? activity, (string Key, object? Value)[] tags)
    {
        if (activity is null)
        {
            return;
        }

        foreach (var (key, value) in tags)
        {
            activity.SetTag(key, value);
        }
    }
}
