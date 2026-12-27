using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

/// <summary>3.8 WS0: the transitions of the Minimal profile (C2, C3) and of the Full one (9b F1, ADR 0162).</summary>
public sealed class PipelineProfileTests
{
    private static AgentRun Minimal(RunLimits? limits = null) =>
        Running(limits: limits ?? RunLimits.Default);

    private static AgentRun Full() => Running(limits: FullLimits);

    private static AgentRun AtTester()
    {
        var run = Full();
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer, PipelineStage.Reviewer);
        return run;
    }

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
    public void FullProfilePassPathRunsTheFiveStages()
    {
        var run = Full();

        foreach (var stage in new[] { PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer, PipelineStage.Reviewer, PipelineStage.Tester })
        {
            Assert.Equal(stage, run.NextStage);
            Ok(Record(run, stage));
        }

        Assert.Null(run.NextStage);
        Assert.Equal(5, run.TotalStageExecutions);
        Assert.Equal((0, 0), (run.ReviewCycles, run.TestCycles));
        Ok(run.Succeed(Proposal(), Now));
    }

    [Theory]
    [InlineData(ReviewFindingKinds.Design, PipelineStage.Architect)]
    [InlineData(ReviewFindingKinds.Pattern, PipelineStage.Architect)]
    [InlineData(ReviewFindingKinds.Other, PipelineStage.Implementer)]
    [InlineData(ReviewFindingKinds.None, PipelineStage.Implementer)]
    [InlineData(ReviewFindingKinds.Design | ReviewFindingKinds.Other, PipelineStage.Architect)]
    [InlineData(ReviewFindingKinds.Pattern | ReviewFindingKinds.Other, PipelineStage.Architect)]
    public void FullProfileBounceRoutingFollowsTheFindings(ReviewFindingKinds findings, PipelineStage next)
    {
        var run = Full();
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer);

        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, findings));

        Assert.Equal(next, run.NextStage);
        Assert.Equal((1, 0), (run.ReviewCycles, run.TestCycles));

        // Whoever works next, the change goes through the implementer and the reviewer again before the tester.
        if (next == PipelineStage.Architect)
        {
            Pass(run, PipelineStage.Architect);
        }

        Pass(run, PipelineStage.Implementer, PipelineStage.Reviewer);
        Assert.Equal(PipelineStage.Tester, run.NextStage);
    }

    [Fact]
    public void FullProfileTesterBounceGoesToTheImplementerThenReviewerAndTester()
    {
        var run = AtTester();

        Ok(Record(run, PipelineStage.Tester, StageOutcome.Bounce));

        Assert.Equal((0, 1), (run.ReviewCycles, run.TestCycles));
        foreach (var stage in new[] { PipelineStage.Implementer, PipelineStage.Reviewer, PipelineStage.Tester })
        {
            Assert.Equal(stage, run.NextStage);
            Ok(Record(run, stage));
        }

        Assert.Null(run.NextStage);
        Assert.Equal(AgentRunStatus.Running, run.Status);
    }

    [Fact]
    public void FullProfileTesterBounceAfterAReviewerBounceKeepsBothCounters()
    {
        var run = Full();
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer);
        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, ReviewFindingKinds.Other));
        Pass(run, PipelineStage.Implementer, PipelineStage.Reviewer);

        Ok(Record(run, PipelineStage.Tester, StageOutcome.Bounce));
        Assert.Equal((1, 1), (run.ReviewCycles, run.TestCycles));

        // A tester bounce does not reset the review loop: the next reviewer bounce is the second one of the run.
        Pass(run, PipelineStage.Implementer);
        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, ReviewFindingKinds.Design));
        Assert.Equal((2, 1), (run.ReviewCycles, run.TestCycles));
        Assert.Equal(PipelineStage.Architect, run.NextStage);
    }

    [Fact]
    public void FullProfileFourthReviewerBounceEscalatesReviewLoopLimit()
    {
        var run = Full();
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer);
        for (var bounce = 1; bounce <= 3; bounce++)
        {
            Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, ReviewFindingKinds.Design));
            Pass(run, PipelineStage.Architect, PipelineStage.Implementer);
        }

        Assert.Equal(AgentRunStatus.Running, run.Status);

        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, ReviewFindingKinds.Design));

        Assert.Equal((AgentRunStatus.Escalated, EscalationKind.ReviewLoopLimit), (run.Status, run.EscalationKind));
        Assert.Equal("The reviewer bounced more than 3 times.", run.FailureReason);
        Assert.Equal(3, run.ReviewCycles);
    }

    [Fact]
    public void FullProfileFourthTesterBounceEscalatesTestLoopLimit()
    {
        var run = AtTester();
        for (var bounce = 1; bounce <= 3; bounce++)
        {
            Ok(Record(run, PipelineStage.Tester, StageOutcome.Bounce));
            Pass(run, PipelineStage.Implementer, PipelineStage.Reviewer);
        }

        Assert.Equal(AgentRunStatus.Running, run.Status);

        Ok(Record(run, PipelineStage.Tester, StageOutcome.Bounce));

        Assert.Equal((AgentRunStatus.Escalated, EscalationKind.TestLoopLimit), (run.Status, run.EscalationKind));
        Assert.Equal("The tester bounced more than 3 times.", run.FailureReason);
        Assert.Equal((0, 3), (run.ReviewCycles, run.TestCycles));
        Assert.Equal(14, run.TotalStageExecutions);
    }

    [Fact]
    public void FullProfileTesterBlockedEscalatesBlocked()
    {
        var run = AtTester();

        Ok(Record(run, PipelineStage.Tester, StageOutcome.Blocked));

        Assert.Equal((AgentRunStatus.Escalated, EscalationKind.Blocked), (run.Status, run.EscalationKind));
        Assert.Equal("The Tester stage was blocked.", run.FailureReason);
        Assert.Equal(0, run.TestCycles);
    }

    [Fact]
    public void FullProfileStageCapEndsTheRunWithLoopsLeft()
    {
        var run = Full();
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer);
        for (var bounce = 1; bounce <= 3; bounce++)
        {
            Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce, ReviewFindingKinds.Design));
            Pass(run, PipelineStage.Architect, PipelineStage.Implementer);
        }

        for (var bounce = 1; bounce <= 2; bounce++)
        {
            Pass(run, PipelineStage.Reviewer);
            Ok(Record(run, PipelineStage.Tester, StageOutcome.Bounce));
            Pass(run, PipelineStage.Implementer);
        }

        Pass(run, PipelineStage.Reviewer);
        Assert.Equal((AgentRunStatus.Running, 19), (run.Status, run.TotalStageExecutions));

        // The third tester bounce is still allowed by its loop (only a fourth would exceed it), but it is the 20th execution.
        Ok(Record(run, PipelineStage.Tester, StageOutcome.Bounce));

        Assert.Equal((AgentRunStatus.Escalated, EscalationKind.StageLimit), (run.Status, run.EscalationKind));
        Assert.Equal((3, 3, 20), (run.ReviewCycles, run.TestCycles, run.TotalStageExecutions));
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
