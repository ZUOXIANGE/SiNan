using System.Diagnostics;
using SiNan.Shared.Diagnostics;
using SiNan.Shared.Results;
using Xunit;

namespace SiNan.UnitTests.Diagnostics;

/// <summary>
/// The tracing helpers must mark a span explicitly: the OpenTelemetry default
/// leaves it unset, which makes a successful operation indistinguishable from a
/// span that never finished.
/// </summary>
public class SiNanActivitiesTests
{
    private static ActivityListener Listen(List<Activity> sink)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == SiNanActivities.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => sink.Add(activity)
        };

        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    [Fact]
    public async Task A_successful_result_marks_the_span_ok_and_keeps_the_tags()
    {
        var sink = new List<Activity>();
        using var listener = Listen(sink);

        var result = await SiNanActivities.TraceResultAsync(
            "unit.trace.success",
            () => Task.FromResult(Result<int>.Success(42)),
            ("unit.key", "value"));

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);

        var activity = Assert.Single(sink, span => span.OperationName == "unit.trace.success");
        Assert.Equal(ActivityStatusCode.Ok, activity.Status);
        Assert.Equal("value", activity.GetTagItem("unit.key"));
    }

    [Fact]
    public async Task A_failed_result_marks_the_span_as_an_error_with_the_message()
    {
        var sink = new List<Activity>();
        using var listener = Listen(sink);

        var result = await SiNanActivities.TraceResultAsync(
            "unit.trace.failure",
            () => Task.FromResult(Result<int>.Failure(Error.NotFound("unit.not_found", "the thing is missing"))));

        Assert.True(result.IsFailure);

        var activity = Assert.Single(sink, span => span.OperationName == "unit.trace.failure");
        Assert.Equal(ActivityStatusCode.Error, activity.Status);
        Assert.Equal("the thing is missing", activity.StatusDescription);
    }

    [Fact]
    public async Task An_exception_marks_the_span_as_an_error_and_is_rethrown()
    {
        var sink = new List<Activity>();
        using var listener = Listen(sink);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SiNanActivities.TraceResultAsync<int>(
                "unit.trace.exception",
                () => throw new InvalidOperationException("boom")));

        var activity = Assert.Single(sink, span => span.OperationName == "unit.trace.exception");
        Assert.Equal(ActivityStatusCode.Error, activity.Status);
        Assert.Equal("boom", activity.StatusDescription);
    }

    [Fact]
    public async Task A_plain_value_operation_is_traced_without_a_status_change()
    {
        var sink = new List<Activity>();
        using var listener = Listen(sink);

        var value = await SiNanActivities.TraceAsync(
            "unit.trace.value",
            () => Task.FromResult("payload"),
            ("unit.key", 7));

        Assert.Equal("payload", value);

        var activity = Assert.Single(sink, span => span.OperationName == "unit.trace.value");
        Assert.Equal(ActivityStatusCode.Unset, activity.Status);
        Assert.Equal(7, activity.GetTagItem("unit.key"));
    }
}
