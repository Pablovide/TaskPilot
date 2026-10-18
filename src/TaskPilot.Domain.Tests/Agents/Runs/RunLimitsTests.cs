using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Runs;

public sealed class RunLimitsTests
{
    [Fact]
    public void DefaultsAreThreeThreeAndTwenty()
    {
        Assert.Equal(3, RunLimits.Default.MaxReviewCycles);
        Assert.Equal(3, RunLimits.Default.MaxTestCycles);
        Assert.Equal(20, RunLimits.Default.MaxStageExecutions);
        Assert.Equal(RunLimits.Default, RunLimits.Create().Value);
    }

    [Fact]
    public void CreateKeepsCustomValues()
    {
        var limits = RunLimits.Create(1, 2, 7).Value;

        Assert.Equal(1, limits.MaxReviewCycles);
        Assert.Equal(2, limits.MaxTestCycles);
        Assert.Equal(7, limits.MaxStageExecutions);
    }

    [Theory]
    [InlineData(0, 3, 20)]
    [InlineData(3, 0, 20)]
    [InlineData(3, 3, 0)]
    [InlineData(-1, 3, 20)]
    public void CreateFailsWhenAnyLimitIsBelowOne(int review, int test, int stages)
    {
        var result = RunLimits.Create(review, test, stages);

        Assert.Equal(AgentErrors.RunLimitsInvalid, result.Error);
    }
}
