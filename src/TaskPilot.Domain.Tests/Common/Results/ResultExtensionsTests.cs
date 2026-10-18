using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tests.Common.Results;

public class ResultExtensionsTests
{
    private static readonly DomainError Sample = DomainError.NotFound("Test.Missing", "missing");

    [Fact]
    public void MatchOnSuccessRunsSuccessBranch()
    {
        var output = Result.Success().Match(() => "ok", error => error.Code);

        Assert.Equal("ok", output);
    }

    [Fact]
    public void MatchOnFailureRunsFailureBranchWithError()
    {
        var output = Result.Failure(Sample).Match(() => "ok", error => error.Code);

        Assert.Equal("Test.Missing", output);
    }

    [Fact]
    public void MatchOfTOnSuccessPassesValue()
    {
        var output = Result.Success(20).Match(value => value + 1, _ => -1);

        Assert.Equal(21, output);
    }

    [Fact]
    public void MatchOfTOnFailurePassesError()
    {
        var output = Result.Failure<int>(Sample).Match(value => value.ToString(System.Globalization.CultureInfo.InvariantCulture), error => error.Description);

        Assert.Equal("missing", output);
    }

    [Fact]
    public void MatchWithNullDelegateThrows()
    {
        Assert.Throws<ArgumentNullException>(() => Result.Success().Match<int>(null!, _ => 0));
        Assert.Throws<ArgumentNullException>(() => Result.Success().Match(() => 0, null!));
    }

    [Fact]
    public void MatchOfTWithNullDelegateThrows()
    {
        Assert.Throws<ArgumentNullException>(() => Result.Success(1).Match<int, int>(null!, _ => 0));
        Assert.Throws<ArgumentNullException>(() => Result.Success(1).Match<int, int>(v => v, null!));
    }

    [Fact]
    public void MatchWithNullResultThrows()
    {
        Result result = null!;

        Assert.Throws<ArgumentNullException>(() => result.Match(() => 0, _ => 0));
    }
}
