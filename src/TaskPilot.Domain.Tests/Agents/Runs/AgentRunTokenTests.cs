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

        Ok(run.AddUsage(Usage(10, 20), Now));
        Ok(run.AddUsage(Usage(5, 5), Now));

        Assert.Equal(15, run.TokenUsage.Input);
        Assert.Equal(25, run.TokenUsage.Output);
        Assert.Equal(40, run.TokenUsage.Total);
    }

    [Fact]
    public void AddUsageAllowsReachingBudgetExactly()
    {
        var run = Running(AgentRunKind.Analyst, 100);

        Assert.True(run.AddUsage(Usage(60, 40), Now).IsSuccess);
        Assert.Equal(100, run.TokenUsage.Total);
    }

    [Fact]
    public void AddUsageOverrunAddsTheUsageAndEscalatesWithTokenBudget()
    {
        var run = Running(AgentRunKind.Analyst, 100);
        Ok(run.AddUsage(Usage(50, 40), Now));

        var result = run.AddUsage(Usage(1, 10), Now);

        Assert.Equal(AgentErrors.TokenBudgetExceeded, result.Error);
        Assert.Equal(101, run.TokenUsage.Total);
        Assert.Equal(AgentRunReasons.TokenBudgetExceeded, run.FailureReason);
        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(EscalationKind.TokenBudget, run.EscalationKind);
        Assert.NotNull(run.FailureReason);
        Assert.Equal(Now, run.FinishedAt);
        var raised = Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents));
        Assert.Equal(EscalationKind.TokenBudget, raised.EscalationKind);
        Assert.Equal(101, raised.TokenUsage.Total);
    }

    [Fact]
    public void AddUsageEscalatesWhenSingleUsageExceedsBudgetAndKeepsIt()
    {
        var run = Running(AgentRunKind.Analyst, 100);

        Assert.Equal(AgentErrors.TokenBudgetExceeded, run.AddUsage(Usage(long.MaxValue / 2, 1), Now).Error);
        Assert.Equal((long.MaxValue / 2) + 1, run.TokenUsage.Total);
        Assert.Equal(EscalationKind.TokenBudget, run.EscalationKind);
    }

    [Fact]
    public void AddUsageFailsWhenRunIsQueued()
    {
        var run = Queued(AgentRunKind.Analyst, 100);

        Assert.Equal(AgentErrors.NotRunning, run.AddUsage(Usage(), Now).Error);
        Assert.Equal(0, run.TokenUsage.Total);
    }

    [Fact]
    public void AddUsageRejectsNull()
    {
        var run = Running(AgentRunKind.Analyst);

        Assert.Throws<ArgumentNullException>(() => run.AddUsage(null!, Now));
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
    public void RecordStageOverrunAddsTheUsageEscalatesAndRecordsNoStage()
    {
        var run = Running(AgentRunKind.Pipeline, 100);
        Ok(run.AddUsage(Usage(60, 30), Now));

        var result = run.RecordStage(PipelineStage.Planner, "plan", StageOutcome.Pass, ReviewFindingKinds.None, Usage(5, 6), Now);

        Assert.Equal(AgentErrors.TokenBudgetExceeded, result.Error);
        Assert.Empty(run.Stages);
        Assert.Equal(101, run.TokenUsage.Total);
        Assert.Equal(PipelineStage.Planner, run.NextStage);
        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(EscalationKind.TokenBudget, run.EscalationKind);
    }

    [Fact]
    public void RecordStageWithWrongStageDoesNotEscalateOnBudget()
    {
        var run = Running(AgentRunKind.Pipeline, 100);

        var result = run.RecordStage(PipelineStage.Tester, "x", StageOutcome.Pass, ReviewFindingKinds.None, Usage(500, 0), Now);

        Assert.Equal(AgentErrors.WrongStage, result.Error);
        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Null(run.EscalationKind);
    }
}
