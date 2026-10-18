using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tests.Common.Results;

public class ResultTests
{
    private static readonly DomainError Sample = DomainError.Validation("Test.Sample", "sample");

    [Fact]
    public void SuccessIsSuccessWithNoError()
    {
        var result = Result.Success();

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal(DomainError.None, result.Error);
    }

    [Fact]
    public void FailureIsFailureWithError()
    {
        var result = Result.Failure(Sample);

        Assert.True(result.IsFailure);
        Assert.False(result.IsSuccess);
        Assert.Equal(Sample, result.Error);
    }

    [Fact]
    public void FailureWithNoneErrorThrows()
    {
        Assert.Throws<InvalidOperationException>(() => Result.Failure(DomainError.None));
    }

    [Fact]
    public void GenericFailureWithNoneErrorThrows()
    {
        Assert.Throws<InvalidOperationException>(() => Result.Failure<int>(DomainError.None));
    }

    [Fact]
    public void SuccessOfTExposesValue()
    {
        var result = Result.Success(42);

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
        Assert.Equal(DomainError.None, result.Error);
    }

    [Fact]
    public void FailureOfTExposesErrorAndValueThrows()
    {
        var result = Result.Failure<int>(Sample);

        Assert.True(result.IsFailure);
        Assert.Equal(Sample, result.Error);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void ImplicitOperatorWrapsValueAsSuccess()
    {
        Result<string> result = "hello";

        Assert.True(result.IsSuccess);
        Assert.Equal("hello", result.Value);
    }

    [Fact]
    public void ImplicitOperatorWithNullIsNullValueFailure()
    {
        string? nothing = null;

        Result<string> result = nothing;

        Assert.True(result.IsFailure);
        Assert.Equal(DomainError.NullValue, result.Error);
    }

    [Fact]
    public void ResultOfTIsAResult()
    {
        Result result = Result.Success(1);

        Assert.True(result.IsSuccess);
    }
}
