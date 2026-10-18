using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Runs;

public sealed class AgentRunTokenTests
{
    [Fact]
    public void AddUsageAccumulates()
    {
        var run = Running(AgentRunKind.Analyst, 100);

        Ok(run.AddUsage(Usage(10, 20)));
        Ok(run.AddUsage(Usage(5, 5)));

        Assert.Equal(15, run.TokenUsage.Input);
        Assert.Equal(25, run.TokenUsage.Output);
        Assert.Equal(40, run.TokenUsage.Total);
    }

    [Fact]
    public void AddUsageAllowsReachingBudgetExactly()
    {
        var run = Running(AgentRunKind.Analyst, 100);

        Assert.True(run.AddUsage(Usage(60, 40)).IsSuccess);
        Assert.Equal(100, run.TokenUsage.Total);
    }

    [Fact]
    public void AddUsageFailsWhenBudgetWouldBeExceededAndLeavesStateUnchanged()
    {
        var run = Running(AgentRunKind.Analyst, 100);
        Ok(run.AddUsage(Usage(50, 40)));

        var result = run.AddUsage(Usage(1, 10));

        Assert.Equal(AgentErrors.TokenBudgetExceeded, result.Error);
        Assert.Equal(90, run.TokenUsage.Total);
        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Empty(run.DomainEvents);
    }

    [Fact]
    public void AddUsageFailsWhenSingleUsageExceedsBudget()
    {
        var run = Running(AgentRunKind.Analyst, 100);

        Assert.Equal(AgentErrors.TokenBudgetExceeded, run.AddUsage(Usage(long.MaxValue / 2, 1)).Error);
        Assert.Equal(0, run.TokenUsage.Total);
    }

    [Fact]
    public void AddUsageFailsWhenRunIsQueued()
    {
        var run = Queued(AgentRunKind.Analyst, 100);

        Assert.Equal(AgentErrors.NotRunning, run.AddUsage(Usage()).Error);
        Assert.Equal(0, run.TokenUsage.Total);
    }

    [Fact]
    public void AddUsageRejectsNull()
    {
        var run = Running(AgentRunKind.Analyst);

        Assert.Throws<ArgumentNullException>(() => run.AddUsage(null!));
    }

    [Fact]
    public void RecordStageCountsItsUsageTowardsTheBudget()
    {
        var run = Running(AgentRunKind.Pipeline, 100);

        Ok(run.RecordStage(PipelineStage.Planner, "plan", StageOutcome.Pass, ReviewFindingKinds.None, Usage(30, 20), Now));

        Assert.Equal(50, run.TokenUsage.Total);
        Assert.Equal(50, run.Stages[0].TokenUsage.Total);
    }

    [Fact]
    public void RecordStageFailsWhenItsUsageExceedsBudgetAndRecordsNothing()
    {
        var run = Running(AgentRunKind.Pipeline, 100);
        Ok(run.AddUsage(Usage(60, 30)));

        var result = run.RecordStage(PipelineStage.Planner, "plan", StageOutcome.Pass, ReviewFindingKinds.None, Usage(5, 6), Now);

        Assert.Equal(AgentErrors.TokenBudgetExceeded, result.Error);
        Assert.Empty(run.Stages);
        Assert.Equal(90, run.TokenUsage.Total);
        Assert.Equal(PipelineStage.Planner, run.NextStage);
    }
}
