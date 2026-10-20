using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Runs;

public sealed class AgentRunPipelineTests
{
    [Fact]
    public void HappyPathWalksEveryStageOnce()
    {
        var run = Running();
        var expected = new[]
        {
            PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer,
            PipelineStage.Reviewer, PipelineStage.Tester,
        };

        foreach (var stage in expected)
        {
            Assert.Equal(stage, run.NextStage);
            Ok(Record(run, stage));
        }

        Assert.Null(run.NextStage);
        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Equal(5, run.TotalStageExecutions);
        Assert.Equal(0, run.ReviewCycles);
        Assert.Equal(0, run.TestCycles);
        Assert.All(run.Stages, s => Assert.Equal(1, s.Cycle));
    }

    [Fact]
    public void RecordStageStoresExecutionDetails()
    {
        var run = Running();
        var at = Now.AddMinutes(4);

        Ok(run.RecordStage(PipelineStage.Planner, "the plan", StageOutcome.Pass, ReviewFindingKinds.None, Usage(3, 4), at));

        var stage = Assert.Single(run.Stages);
        Assert.Equal(PipelineStage.Planner, stage.Stage);
        Assert.Equal("the plan", stage.Output);
        Assert.Equal(StageOutcome.Pass, stage.Outcome);
        Assert.Equal(7, stage.TokenUsage.Total);
        Assert.Equal(at, stage.At);
        Assert.Equal(1, stage.Cycle);
    }

    [Fact]
    public void ReviewerBounceWithDesignFindingRestartsAtArchitect()
    {
        var run = ToReviewer();

        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, ReviewFindingKinds.Design));

        Assert.Equal(PipelineStage.Architect, run.NextStage);
        Assert.Equal(1, run.ReviewCycles);
        Assert.Equal(AgentRunStatus.Running, run.Status);
    }

    [Fact]
    public void ReviewerBounceWithPatternFindingRestartsAtArchitect()
    {
        var run = ToReviewer();

        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, ReviewFindingKinds.Pattern | ReviewFindingKinds.Other));

        Assert.Equal(PipelineStage.Architect, run.NextStage);
    }

    [Fact]
    public void ReviewerBounceWithOtherFindingRestartsAtImplementer()
    {
        var run = ToReviewer();

        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, ReviewFindingKinds.Other));

        Assert.Equal(PipelineStage.Implementer, run.NextStage);
        Assert.Equal(1, run.ReviewCycles);
    }

    [Fact]
    public void ReviewerBounceWithoutFindingsRestartsAtImplementer()
    {
        var run = ToReviewer();

        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce));

        Assert.Equal(PipelineStage.Implementer, run.NextStage);
    }

    [Fact]
    public void TesterBounceRestartsAtImplementerAndCountsTestCycle()
    {
        var run = ToReviewer();
        Ok(Record(run, PipelineStage.Reviewer));

        Ok(Record(run, PipelineStage.Tester, StageOutcome.Bounce));

        Assert.Equal(PipelineStage.Implementer, run.NextStage);
        Assert.Equal(1, run.TestCycles);
        Assert.Equal(0, run.ReviewCycles);
    }

    [Fact]
    public void CycleNumbersGrowPerStageKind()
    {
        var run = ToReviewer();
        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, ReviewFindingKinds.Design));
        Pass(run, PipelineStage.Architect, PipelineStage.Implementer);

        Assert.Equal(1, run.Stages.Single(s => s.Stage == PipelineStage.Reviewer).Cycle);
        Assert.Equal(2, run.Stages.Last(s => s.Stage == PipelineStage.Architect).Cycle);
        Assert.Equal(2, run.Stages.Last(s => s.Stage == PipelineStage.Implementer).Cycle);
        Assert.Equal(1, run.Stages.Single(s => s.Stage == PipelineStage.Planner).Cycle);
    }

    [Fact]
    public void ReviewerBounceBeyondMaximumEscalatesTheRun()
    {
        var run = Running(limits: Limits(review: 2));
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer);
        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce));
        Ok(Record(run, PipelineStage.Implementer));
        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce));
        Ok(Record(run, PipelineStage.Implementer));
        Assert.Equal(2, run.ReviewCycles);
        Assert.Equal(AgentRunStatus.Running, run.Status);

        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce));

        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(2, run.ReviewCycles);
        Assert.NotNull(run.FailureReason);
        Assert.NotNull(run.FinishedAt);
        var raised = Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents));
        Assert.Equal(AgentRunStatus.Running, raised.From);
        Assert.Equal(AgentRunStatus.Escalated, raised.To);
        Assert.Equal(EscalationKind.ReviewLoopLimit, raised.EscalationKind);
        Assert.Equal(EscalationKind.ReviewLoopLimit, run.EscalationKind);
    }

    [Fact]
    public void TesterBounceBeyondMaximumEscalatesTheRun()
    {
        var run = Running(limits: Limits(test: 1));
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer, PipelineStage.Reviewer);
        Ok(Record(run, PipelineStage.Tester, StageOutcome.Bounce));
        Pass(run, PipelineStage.Implementer, PipelineStage.Reviewer);
        Assert.Equal(AgentRunStatus.Running, run.Status);

        Ok(Record(run, PipelineStage.Tester, StageOutcome.Bounce));

        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(1, run.TestCycles);
        Assert.Equal(EscalationKind.TestLoopLimit, run.EscalationKind);
    }

    [Fact]
    public void DefaultLoopMaximumIsThree()
    {
        var run = ToReviewer();
        for (var i = 0; i < 3; i++)
        {
            Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce));
            Ok(Record(run, PipelineStage.Implementer));
        }

        Assert.Equal(3, run.ReviewCycles);
        Assert.Equal(AgentRunStatus.Running, run.Status);

        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce));

        Assert.Equal(AgentRunStatus.Escalated, run.Status);
    }

    [Fact]
    public void GlobalStageCapEscalatesWhenPipelineIsStillIncomplete()
    {
        var run = Running(limits: Limits(stages: 5));
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer, PipelineStage.Reviewer);
        Assert.Equal(AgentRunStatus.Running, run.Status);

        // The fifth execution bounces back, so a sixth would be needed: the cap of five escalates.
        Ok(Record(run, PipelineStage.Tester, StageOutcome.Bounce));

        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(5, run.TotalStageExecutions);
        Assert.Equal(EscalationKind.StageLimit, run.EscalationKind);
    }

    [Fact]
    public void GlobalStageCapDoesNotEscalateWhenLastAllowedStageCompletesThePipeline()
    {
        var run = Running(limits: Limits(stages: 5));

        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer, PipelineStage.Reviewer, PipelineStage.Tester);

        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Null(run.NextStage);
        Assert.True(run.Succeed(Proposal(), Now).IsSuccess);
    }

    [Fact]
    public void DefaultGlobalCapIsTwentyStageExecutions()
    {
        var run = Running(limits: Limits(review: 100, test: 100));
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer);
        while (run.Status == AgentRunStatus.Running)
        {
            Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce));
            if (run.Status == AgentRunStatus.Running)
            {
                Ok(Record(run, PipelineStage.Implementer));
            }
        }

        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(20, run.TotalStageExecutions);
    }

    [Theory]
    [InlineData(PipelineStage.Planner)]
    [InlineData(PipelineStage.Architect)]
    [InlineData(PipelineStage.Implementer)]
    [InlineData(PipelineStage.Reviewer)]
    [InlineData(PipelineStage.Tester)]
    public void BlockedStageEscalatesTheRun(PipelineStage stage)
    {
        var run = Running();
        foreach (var earlier in Enum.GetValues<PipelineStage>().TakeWhile(s => s != stage))
        {
            Ok(Record(run, earlier));
        }

        Ok(Record(run, stage, StageOutcome.Blocked));

        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(stage, run.Stages[^1].Stage);
        Assert.Equal(StageOutcome.Blocked, run.Stages[^1].Outcome);
        Assert.Contains(stage.ToString(), run.FailureReason, StringComparison.Ordinal);
        Assert.Equal(EscalationKind.Blocked, run.EscalationKind);
        Assert.Equal(EscalationKind.Blocked, Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents)).EscalationKind);
    }

    [Fact]
    public void RecordStageFailsOnAnalystRun()
    {
        var run = Running(AgentRunKind.Analyst);

        Assert.Equal(AgentErrors.NotPipelineRun, Record(run, PipelineStage.Planner).Error);
        Assert.Empty(run.Stages);
    }

    [Fact]
    public void RecordStageFailsWhenRunIsNotRunning()
    {
        var run = Queued();

        Assert.Equal(AgentErrors.NotRunning, Record(run, PipelineStage.Planner).Error);
        Assert.Empty(run.Stages);
    }

    [Fact]
    public void RecordStageFailsForStageOutOfOrder()
    {
        var run = Running();

        Assert.Equal(AgentErrors.WrongStage, Record(run, PipelineStage.Implementer).Error);
        Assert.Empty(run.Stages);
        Assert.Equal(PipelineStage.Planner, run.NextStage);
    }

    [Fact]
    public void RecordStageFailsOnceAllStagesPassed()
    {
        var run = CompletedPipeline();

        Assert.Equal(AgentErrors.PipelineCompleted, Record(run, PipelineStage.Tester).Error);
        Assert.Equal(5, run.TotalStageExecutions);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RecordStageFailsWithoutOutput(string? output)
    {
        var run = Running();

        var result = run.RecordStage(PipelineStage.Planner, output, StageOutcome.Pass, ReviewFindingKinds.None, Usage(), Now);

        Assert.Equal(AgentErrors.StageOutputRequired, result.Error);
        Assert.Empty(run.Stages);
    }

    [Theory]
    [InlineData(PipelineStage.Planner)]
    [InlineData(PipelineStage.Architect)]
    [InlineData(PipelineStage.Implementer)]
    public void OnlyReviewerAndTesterCanBounce(PipelineStage stage)
    {
        var run = Running();
        foreach (var earlier in Enum.GetValues<PipelineStage>().TakeWhile(s => s != stage))
        {
            Ok(Record(run, earlier));
        }

        var result = Record(run, stage, StageOutcome.Bounce);

        Assert.Equal(AgentErrors.StageCannotBounce, result.Error);
        Assert.Equal(stage, run.NextStage);
    }

    [Fact]
    public void FindingsAreOnlyAllowedOnReviewerBounce()
    {
        var run = Running();

        Assert.Equal(
            AgentErrors.FindingsNotAllowed,
            Record(run, PipelineStage.Planner, StageOutcome.Pass, ReviewFindingKinds.Design).Error);

        var atReviewer = ToReviewer();
        Assert.Equal(
            AgentErrors.FindingsNotAllowed,
            Record(atReviewer, PipelineStage.Reviewer, StageOutcome.Pass, ReviewFindingKinds.Design).Error);
        Assert.Empty(run.Stages);
        Assert.Equal(3, atReviewer.TotalStageExecutions);
    }

    [Fact]
    public void RecordStageRejectsUnknownOutcome()
    {
        var run = Running();

        Assert.Throws<ArgumentOutOfRangeException>(() => Record(run, PipelineStage.Planner, (StageOutcome)7));
    }

    [Fact]
    public void RecordStageRejectsNullUsage()
    {
        var run = Running();

        Assert.Throws<ArgumentNullException>(
            () => run.RecordStage(PipelineStage.Planner, "x", StageOutcome.Pass, ReviewFindingKinds.None, null!, Now));
    }

    [Fact]
    public void EscalatedRunCannotRecordMoreStages()
    {
        var run = Running();
        Ok(Record(run, PipelineStage.Planner, StageOutcome.Blocked));

        Assert.Equal(AgentErrors.NotRunning, Record(run, PipelineStage.Architect).Error);
        Assert.Single(run.Stages);
    }

    private static AgentRun ToReviewer()
    {
        var run = Running();
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer);
        run.ClearDomainEvents();
        return run;
    }

    [Fact]
    public void RecordStageRejectsUndefinedFindingBits()
    {
        var run = Running();
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, (ReviewFindingKinds)64));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, ReviewFindingKinds.Design | (ReviewFindingKinds)8));
        Assert.DoesNotContain(run.Stages, s => s.Stage == PipelineStage.Reviewer);
    }
}
