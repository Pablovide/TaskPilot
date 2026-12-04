using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Runs;

public sealed class AgentRunRecoveryTests
{
    [Fact]
    public void QueuedRunHasAttemptZero()
    {
        Assert.Equal(0, Queued().Attempt);
    }

    [Fact]
    public void StartIncrementsAttempt()
    {
        var run = Queued();

        Ok(run.Start(Now));

        Assert.Equal(1, run.Attempt);
    }

    [Fact]
    public void InterruptReturnsRunToQueuedWhileAttemptsRemain()
    {
        var run = Running();
        var at = Now.AddMinutes(3);

        var result = run.Interrupt(at);

        Assert.True(result.IsSuccess);
        Assert.Equal(AgentRunStatus.Queued, run.Status);
        Assert.Null(run.StartedAt);
        Assert.Null(run.FinishedAt);
        Assert.False(run.IsTerminal);
        var raised = Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents));
        Assert.Equal((AgentRunStatus.Running, AgentRunStatus.Queued), (raised.From, raised.To));
        Assert.Equal(Actor.Agent(), raised.Actor);
        Assert.Null(raised.EscalationKind);
    }

    [Fact]
    public void InterruptedRunCanBeStartedAgain()
    {
        var run = Running();
        Ok(run.Interrupt(Now));

        Ok(run.Start(Now.AddMinutes(1)));

        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Equal(2, run.Attempt);
        Assert.Equal(Now.AddMinutes(1), run.StartedAt);
    }

    [Fact]
    public void InterruptFailsTheRunOnceAttemptsAreUsedUp()
    {
        var run = Running(limits: RunLimits.Create(maxAttempts: 2).Value);
        Ok(run.Interrupt(Now));
        Ok(run.Start(Now));
        run.ClearDomainEvents();
        var at = Now.AddMinutes(9);

        Ok(run.Interrupt(at));

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal(AgentRunReasons.WorkerInterrupted, run.FailureReason);
        Assert.Equal("Worker interrupted too many times.", run.FailureReason);
        Assert.Equal(at, run.FinishedAt);
        Assert.True(run.IsTerminal);
        var raised = Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents));
        Assert.Equal((AgentRunStatus.Running, AgentRunStatus.Failed), (raised.From, raised.To));
    }

    [Fact]
    public void DefaultLimitsAllowThreeAttempts()
    {
        var run = Queued();
        for (var i = 0; i < 2; i++)
        {
            Ok(run.Start(Now));
            Ok(run.Interrupt(Now));
            Assert.Equal(AgentRunStatus.Queued, run.Status);
        }

        Ok(run.Start(Now));
        Ok(run.Interrupt(Now));

        Assert.Equal(3, run.Attempt);
        Assert.Equal(AgentRunStatus.Failed, run.Status);
    }

    [Fact]
    public void InterruptFailsWhenQueued()
    {
        var run = Queued();

        Assert.Equal(AgentErrors.InvalidTransition, run.Interrupt(Now).Error);
        Assert.Equal(AgentRunStatus.Queued, run.Status);
        Assert.Empty(run.DomainEvents);
    }

    [Fact]
    public void InterruptKeepsRecordedStagesAndResumesAtNextStage()
    {
        var run = Running();
        Pass(run, PipelineStage.Planner, PipelineStage.Architect);
        var usage = run.TokenUsage;

        Ok(run.Interrupt(Now));
        Ok(run.Start(Now));

        Assert.Equal(2, run.Stages.Count);
        Assert.Equal(PipelineStage.Implementer, run.NextStage);
        Assert.Equal(usage, run.TokenUsage);
        Ok(Record(run, PipelineStage.Implementer));
        Assert.Equal(PipelineStage.Reviewer, run.NextStage);
    }

    [Fact]
    public void InterruptKeepsLoopCounters()
    {
        var run = Running();
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer);
        Ok(Record(run, PipelineStage.Reviewer, StageOutcome.Bounce));

        Ok(run.Interrupt(Now));

        Assert.Equal(1, run.ReviewCycles);
        Assert.Equal(PipelineStage.Implementer, run.NextStage);
    }

    [Fact]
    public void QueuedAfterInterruptCanBeCancelled()
    {
        var run = Running();
        Ok(run.Interrupt(Now));

        Ok(run.Cancel(Actor.Human(UserId.New()), Now));

        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
    }

    [Fact]
    public void QueuedRunCannotRecordStagesOrUsage()
    {
        var run = Running();
        Ok(run.Interrupt(Now));

        Assert.Equal(AgentErrors.NotRunning, Record(run, PipelineStage.Planner).Error);
        Assert.Equal(AgentErrors.NotRunning, run.AddUsage(Usage(), Now).Error);
    }

    [Fact]
    public void IllegalTransitionsFromQueuedAreRejected()
    {
        var run = Queued();

        Assert.Equal(AgentErrors.InvalidTransition, run.Succeed(null, Now).Error);
        Assert.Equal(AgentErrors.InvalidTransition, run.Fail("x", Now).Error);
        Assert.Equal(AgentErrors.InvalidTransition, run.Escalate(EscalationKind.Blocked, "x", Now).Error);
        Assert.Equal(AgentErrors.InvalidTransition, run.Interrupt(Now).Error);
        Assert.Empty(run.DomainEvents);
    }

    [Fact]
    public void RunningRunCannotBeStartedAgain()
    {
        var run = Running();

        Assert.Equal(AgentErrors.InvalidTransition, run.Start(Now).Error);
        Assert.Equal(1, run.Attempt);
    }
}
