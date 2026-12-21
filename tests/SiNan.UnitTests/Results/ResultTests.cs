using SiNan.Shared.Results;
using Xunit;

namespace SiNan.UnitTests.Results;

public class ResultTests
{
    [Fact]
    public void Success_result_carries_no_error()
    {
        var result = Result.Success();

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal(Error.None, result.Error);
    }

    [Fact]
    public void Failure_result_requires_an_error()
    {
        Assert.Throws<InvalidOperationException>(() => Result.Failure(Error.None));
    }

    [Fact]
    public void Successful_result_cannot_carry_an_error()
    {
        var error = Error.NotFound("config.not_found", "Configuration does not exist.");

        Assert.Throws<InvalidOperationException>(() => new FailingResult(error));
    }

    [Fact]
    public void Value_of_a_failed_result_cannot_be_accessed()
    {
        var result = Result<string>.Failure(Error.NotFound("config.not_found", "Configuration does not exist."));

        Assert.True(result.IsFailure);
        Assert.Throws<InvalidOperationException>(() => _ = result.Value);
        Assert.False(result.TryGetValue(out var value));
        Assert.Null(value);
    }

    [Fact]
    public void Value_of_a_successful_result_is_returned()
    {
        var result = Result<string>.Success("value");

        Assert.True(result.IsSuccess);
        Assert.Equal("value", result.Value);
        Assert.True(result.TryGetValue(out var value));
        Assert.Equal("value", value);
    }

    private sealed class FailingResult : Result
    {
        public FailingResult(Error error)
            : base(true, error)
        {
        }
    }
}
