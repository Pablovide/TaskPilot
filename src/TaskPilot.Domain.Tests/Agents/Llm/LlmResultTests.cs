using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Llm;

public sealed class LlmResultTests
{
    private static readonly TokenUsage Usage = TokenUsage.Create(3, 4).Value;

    [Fact]
    public void CompletionDefaultsToMeasuredUsage()
    {
        var completion = new LlmCompletion<PlannerOutput>(new PlannerOutput("p", ["s"], [], ["README"], null), "{}", Usage, "m");

        Assert.False(completion.UsageEstimated);
        Assert.True(new LlmCompletion<PlannerOutput>(new PlannerOutput("p", ["s"], [], ["README"], null), "{}", Usage, "m", true).UsageEstimated);
    }

    [Fact]
    public void SuccessExposesTheCompletionAndNoFailure()
    {
        var completion = new LlmCompletion<PlannerOutput>(new PlannerOutput("p", ["s"], [], ["README"], null), "{}", Usage, "m");

        var result = LlmResult.Success(completion);

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Same(completion, result.Completion);
        Assert.Throws<InvalidOperationException>(() => result.Failure);
        Assert.True(result.ToResult().IsSuccess);
    }

    [Fact]
    public void FailureExposesTheFailureAndNoCompletion()
    {
        var result = LlmResult.Fail<PlannerOutput>(LlmErrors.RateLimited);

        Assert.True(result.IsFailure);
        Assert.Equal(LlmErrors.RateLimited, result.Error);
        Assert.Null(result.Failure.RawText);
        Assert.Throws<InvalidOperationException>(() => result.Completion);
        Assert.Equal(LlmErrors.RateLimited, result.ToResult().Error);
    }

    [Fact]
    public void InvalidOutputKeepsTheRawTextDetailUsageAndModel()
    {
        var failure = LlmFailure.InvalidOutput("not json", "$: the output is not valid JSON.", Usage, "qwen", usageEstimated: true);

        var result = LlmResult.Fail<PlannerOutput>(failure);

        Assert.Equal(LlmErrors.InvalidOutput, result.Error);
        Assert.Equal("not json", result.Failure.RawText);
        Assert.Equal("$: the output is not valid JSON.", result.Failure.Detail);
        Assert.Equal(Usage, result.Failure.Usage);
        Assert.Equal("qwen", result.Failure.Model);
        Assert.True(result.Failure.UsageEstimated);
    }

    [Fact]
    public void FailureOfRejectsNullAndNoneErrors()
    {
        Assert.Throws<ArgumentNullException>(() => LlmFailure.Of(null!));
        Assert.Throws<ArgumentException>(() => LlmFailure.Of(TaskPilot.Domain.Common.Results.DomainError.None));
        Assert.Throws<ArgumentNullException>(() => LlmFailure.InvalidOutput(null!, "d", null, null));
        Assert.Throws<ArgumentNullException>(() => LlmResult.Fail<PlannerOutput>((LlmFailure)null!));
        Assert.Throws<ArgumentNullException>(() => LlmResult.Success<PlannerOutput>(null!));
    }
}
