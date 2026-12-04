using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

/// <summary>3.8 WS0: the Minimal profile transitions (C2, C3) next to the unchanged Full profile.</summary>
public sealed class PipelineProfileTests
{
    private static AgentRun Minimal(RunLimits? limits = null) =>
        Running(limits: limits ?? RunLimits.Default);

    [Fact]
    public void MinimalProfilePassPathPlannerImplementerReviewerThenNextStageNull()
    {
        var run = Minimal();

        foreach (var stage in new[] { PipelineStage.Planner, PipelineStage.Implementer, PipelineStage.Reviewer })
        {
            Assert.Equal(stage, run.NextStage);
            Ok(Record(run, stage));
        }

        Assert.Null(run.NextStage);
        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Equal(3, run.TotalStageExecutions);
        Ok(run.Succeed(Proposal(), Now));
        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
    }

    [Theory]
    [InlineData(ReviewFindingKinds.None)]
    [InlineData(ReviewFindingKinds.Design)]
    [InlineData(ReviewFindingKinds.Pattern)]
    [InlineData(ReviewFindingKinds.Design | ReviewFindingKinds.Pattern | ReviewFindingKinds.Other)]
    public void MinimalProfileReviewerBounceGoesToImplementerWhateverFindings(ReviewFindingKinds findings)
    {
        var run = Minimal();
        Pass(run, PipelineStage.Planner, PipelineStage.Implementer);

        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, findings));

        Assert.Equal(PipelineStage.Implementer, run.NextStage);
        Assert.Equal(1, run.ReviewCycles);
        Assert.Equal(findings, run.Stages[^1].Findings);
    }

    [Fact]
    public void MinimalProfileFourthBounceEscalatesReviewLoopLimitWithThreeCycles()
    {
        var run = Minimal();
        Pass(run, PipelineStage.Planner, PipelineStage.Implementer);
        for (var bounce = 1; bounce <= 3; bounce++)
        {
            Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce));
            Ok(Record(run, PipelineStage.Implementer));
        }

        Assert.Equal(AgentRunStatus.Running, run.Status);

        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce));

        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(EscalationKind.ReviewLoopLimit, run.EscalationKind);
        Assert.Equal(3, run.ReviewCycles);
        Assert.Equal(9, run.TotalStageExecutions);
    }

    [Theory]
    [InlineData(PipelineStage.Planner)]
    [InlineData(PipelineStage.Implementer)]
    [InlineData(PipelineStage.Reviewer)]
    public void MinimalProfileBlockedStageEscalatesBlocked(PipelineStage stage)
    {
        var run = Minimal();
        var sequence = new[] { PipelineStage.Planner, PipelineStage.Implementer, PipelineStage.Reviewer };
        Pass(run, sequence.TakeWhile(s => s != stage).ToArray());

        Ok(Record(run, stage, StageOutcome.Blocked));

        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(EscalationKind.Blocked, run.EscalationKind);
        Assert.Equal(StageOutcome.Blocked, run.Stages[^1].Outcome);
    }

    [Fact]
    public void MinimalProfileStageCapEscalates()
    {
        var run = Minimal(RunLimits.Create(maxStageExecutions: 4).Value);
        Pass(run, PipelineStage.Planner, PipelineStage.Implementer);
        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce));
        Assert.Equal(AgentRunStatus.Running, run.Status);

        // The fourth execution still leaves a stage to run, so a fifth would be needed: the cap of four escalates.
        Ok(Record(run, PipelineStage.Implementer));

        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(EscalationKind.StageLimit, run.EscalationKind);
        Assert.Equal(4, run.TotalStageExecutions);
    }

    [Theory]
    [InlineData(PipelineStage.Architect)]
    [InlineData(PipelineStage.Tester)]
    public void MinimalProfileArchitectOrTesterIsWrongStage(PipelineStage stage)
    {
        var run = Minimal();
        Assert.Equal(AgentErrors.WrongStage, Record(run, stage).Error);

        Pass(run, PipelineStage.Planner);
        Assert.Equal(AgentErrors.WrongStage, Record(run, stage).Error);

        Pass(run, PipelineStage.Implementer);
        Assert.Equal(AgentErrors.WrongStage, Record(run, stage).Error);

        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, ReviewFindingKinds.Design));
        Assert.Equal(PipelineStage.Implementer, run.NextStage);
        Assert.Equal(AgentErrors.WrongStage, Record(run, stage).Error);
        Assert.Equal(3, run.TotalStageExecutions);
    }

    [Fact]
    public void FullProfileDesignFindingsStillGoToArchitect()
    {
        var run = Running(limits: FullLimits);
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer);

        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, ReviewFindingKinds.Design));

        Assert.Equal(PipelineProfile.Full, run.Limits.Profile);
        Assert.Equal(PipelineStage.Architect, run.NextStage);
        Assert.Equal(1, run.ReviewCycles);
    }

    [Fact]
    public void RunLimitsDefaultProfileIsMinimal()
    {
        Assert.Equal(PipelineProfile.Minimal, RunLimits.Default.Profile);
        Assert.Equal(PipelineProfile.Minimal, RunLimits.Create().Value.Profile);
        Assert.Equal(PipelineProfile.Full, RunLimits.Create(profile: PipelineProfile.Full).Value.Profile);
        Assert.Equal(0, (int)PipelineProfile.Minimal);
        Assert.Equal(1, (int)PipelineProfile.Full);
        Assert.Throws<ArgumentOutOfRangeException>(() => RunLimits.Create(profile: (PipelineProfile)5));
    }
}
