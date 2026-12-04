using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Runs;

public sealed class AgentRunLifecycleTests
{
    [Theory]
    [InlineData(AgentRunKind.Analyst)]
    [InlineData(AgentRunKind.Pipeline)]
    public void QueueCreatesQueuedRunWithZeroUsage(AgentRunKind kind)
    {
        var taskId = TaskItemId.New();

        var result = AgentRun.Queue(taskId, kind, 500, RunLimits.Default, Actor.Human(Human), Now);

        Assert.True(result.IsSuccess);
        var run = result.Value;
        Assert.Equal(taskId, run.TaskItemId);
        Assert.Equal(kind, run.Kind);
        Assert.Equal(AgentRunStatus.Queued, run.Status);
        Assert.Equal(500, run.TokenBudget);
        Assert.Equal(0, run.TokenUsage.Total);
        Assert.Equal(Now, run.QueuedAt);
        Assert.Null(run.StartedAt);
        Assert.Null(run.FinishedAt);
        Assert.Null(run.FailureReason);
        Assert.Null(run.Proposal);
        Assert.Empty(run.Stages);
        Assert.Equal(kind == AgentRunKind.Pipeline ? PipelineStage.Planner : null, run.NextStage);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void QueueFailsWhenBudgetIsNotPositive(int budget)
    {
        var result = AgentRun.Queue(TaskItemId.New(), AgentRunKind.Analyst, budget, RunLimits.Default, Actor.Human(Human), Now);

        Assert.Equal(AgentErrors.TokenBudgetInvalid, result.Error);
    }

    [Fact]
    public void QueueFailsWithoutTask()
    {
        var result = AgentRun.Queue(default, AgentRunKind.Analyst, 10, RunLimits.Default, Actor.Human(Human), Now);

        Assert.Equal(AgentErrors.TaskRequired, result.Error);
    }

    [Fact]
    public void QueueThrowsForProgrammingErrors()
    {
        Assert.Throws<ArgumentNullException>(() => AgentRun.Queue(TaskItemId.New(), AgentRunKind.Analyst, 10, null!, Actor.Human(Human), Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => AgentRun.Queue(TaskItemId.New(), (AgentRunKind)9, 10, RunLimits.Default, Actor.Human(Human), Now));
    }

    [Fact]
    public void StartMovesToRunningAndRaisesEvent()
    {
        var run = Queued(AgentRunKind.Analyst);
        var at = Now.AddMinutes(1);

        var result = run.Start(at);

        Assert.True(result.IsSuccess);
        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Equal(at, run.StartedAt);
        var raised = Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents));
        Assert.Equal(run.Id, raised.RunId);
        Assert.Equal(run.TaskItemId, raised.TaskItemId);
        Assert.Equal(AgentRunStatus.Queued, raised.From);
        Assert.Equal(AgentRunStatus.Running, raised.To);
        Assert.Equal(Actor.Agent(), raised.Actor);
        Assert.Equal(at, raised.OccurredAt);
    }

    [Fact]
    public void StartFailsWhenAlreadyRunning()
    {
        var run = Running(AgentRunKind.Analyst);

        Assert.Equal(AgentErrors.InvalidTransition, run.Start(Now).Error);
        Assert.Empty(run.DomainEvents);
    }

    [Fact]
    public void AnalystRunSucceedsWithoutProposal()
    {
        var run = Running(AgentRunKind.Analyst);
        var at = Now.AddMinutes(2);

        var result = run.Succeed(null, at);

        Assert.True(result.IsSuccess);
        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
        Assert.Equal(at, run.FinishedAt);
        Assert.Null(run.Proposal);
        var raised = Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents));
        Assert.Equal(AgentRunStatus.Succeeded, raised.To);
    }

    [Fact]
    public void AnalystRunCannotCarryProposal()
    {
        var run = Running(AgentRunKind.Analyst);

        var result = run.Succeed(Proposal(), Now);

        Assert.Equal(AgentErrors.ProposalNotAllowed, result.Error);
        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Null(run.Proposal);
    }

    [Fact]
    public void PipelineRunSucceedsWithProposalAfterTesterPassed()
    {
        var run = CompletedPipeline();
        var proposal = Proposal();

        var result = run.Succeed(proposal, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
        Assert.Same(proposal, run.Proposal);
    }

    [Fact]
    public void PipelineRunNeedsProposalToSucceed()
    {
        var run = CompletedPipeline();

        Assert.Equal(AgentErrors.ProposalRequired, run.Succeed(null, Now).Error);
        Assert.Equal(AgentRunStatus.Running, run.Status);
    }

    [Fact]
    public void PipelineRunCannotSucceedBeforeTesterPassed()
    {
        var run = Running();
        Pass(run, PipelineStage.Planner, PipelineStage.Architect);

        Assert.Equal(AgentErrors.PipelineNotCompleted, run.Succeed(Proposal(), Now).Error);
        Assert.Null(run.Proposal);
        Assert.Equal(AgentRunStatus.Running, run.Status);
    }

    [Fact]
    public void QueuedRunCannotSucceed()
    {
        var run = Queued(AgentRunKind.Analyst);

        Assert.Equal(AgentErrors.InvalidTransition, run.Succeed(null, Now).Error);
    }

    [Fact]
    public void FailStoresReasonAndFinishes()
    {
        var run = Running();
        var at = Now.AddMinutes(3);

        var result = run.Fail("  llm unreachable ", at);

        Assert.True(result.IsSuccess);
        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal("llm unreachable", run.FailureReason);
        Assert.Equal(at, run.FinishedAt);
        Assert.Equal(AgentRunStatus.Failed, Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents)).To);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void FailRequiresReason(string? reason)
    {
        var run = Running();

        Assert.Equal(AgentErrors.FailureReasonRequired, run.Fail(reason, Now).Error);
        Assert.Equal(AgentRunStatus.Running, run.Status);
    }

    [Fact]
    public void QueuedRunCannotFail()
    {
        var run = Queued();

        Assert.Equal(AgentErrors.InvalidTransition, run.Fail("x", Now).Error);
    }

    [Fact]
    public void CancelWorksFromQueued()
    {
        var run = Queued();

        Assert.True(run.Cancel(Actor.Human(UserId.New()), Now).IsSuccess);
        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
        Assert.Equal(Now, run.FinishedAt);
        Assert.Null(run.StartedAt);
        var raised = Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents));
        Assert.Equal(AgentRunStatus.Queued, raised.From);
        Assert.Equal(AgentRunStatus.Cancelled, raised.To);
    }

    [Fact]
    public void CancelEventCarriesTheCancellingActor()
    {
        var run = Running();
        var by = Actor.Human(UserId.New());

        Ok(run.Cancel(by, Now));

        Assert.Equal(by, Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents)).Actor);
    }

    [Fact]
    public void CancelWithoutActorIsAProgrammingError()
    {
        Assert.Throws<ArgumentNullException>(() => Running().Cancel(null!, Now));
    }

    [Theory]
    [InlineData(AgentRunKind.Analyst)]
    [InlineData(AgentRunKind.Pipeline)]
    public void EscalateFromRunningSetsEscalatedWithReason(AgentRunKind kind)
    {
        var run = Running(kind);
        var at = Now.AddMinutes(2);

        var result = run.Escalate(EscalationKind.MissingContext, "  Missing context  ", at);

        Assert.True(result.IsSuccess);
        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal("Missing context", run.FailureReason);
        Assert.Equal(EscalationKind.MissingContext, run.EscalationKind);
        Assert.Equal(EscalationKind.MissingContext, Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents)).EscalationKind);
        Assert.Equal(at, run.FinishedAt);
        Assert.True(run.IsTerminal);
        var raised = Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents));
        Assert.Equal(AgentRunStatus.Running, raised.From);
        Assert.Equal(AgentRunStatus.Escalated, raised.To);
        Assert.Equal(Actor.Agent(), raised.Actor);
    }

    [Fact]
    public void EscalateRejectsUndefinedKind()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Running().Escalate((EscalationKind)99, "why", Now));
    }

    [Fact]
    public void EscalateFailsWhenQueued()
    {
        var run = Queued();

        Assert.Equal(AgentErrors.InvalidTransition, run.Escalate(EscalationKind.Blocked, "why", Now).Error);
        Assert.Equal(AgentRunStatus.Queued, run.Status);
        Assert.Empty(run.DomainEvents);
    }

    [Fact]
    public void EscalateFailsWhenAlreadyTerminal()
    {
        var run = Running();
        Ok(run.Fail("boom", Now));

        Assert.Equal(AgentErrors.InvalidTransition, run.Escalate(EscalationKind.Blocked, "why", Now).Error);
        Assert.Equal(AgentRunStatus.Failed, run.Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EscalateFailsWithoutReason(string? reason)
    {
        var run = Running();

        Assert.Equal(AgentErrors.FailureReasonRequired, run.Escalate(EscalationKind.Blocked, reason, Now).Error);
        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Null(run.FailureReason);
    }

    [Fact]
    public void StagesCannotBeMutatedThroughTheExposedList()
    {
        var run = Running();
        Ok(Record(run, PipelineStage.Planner));

        Assert.False(run.Stages is List<StageExecution>);
    }

    [Fact]
    public void CancelWorksFromRunning()
    {
        var run = Running();

        Assert.True(run.Cancel(Actor.Human(UserId.New()), Now).IsSuccess);
        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
    }

    [Fact]
    public void TerminalStatesAreFinal()
    {
        foreach (var run in TerminalRuns())
        {
            var status = run.Status;
            var events = run.DomainEvents.Count;

            Assert.True(run.IsTerminal);
            Assert.Equal(AgentErrors.InvalidTransition, run.Start(Now).Error);
            Assert.Equal(AgentErrors.InvalidTransition, run.Succeed(null, Now).Error);
            Assert.Equal(AgentErrors.InvalidTransition, run.Fail("again", Now).Error);
            Assert.Equal(AgentErrors.InvalidTransition, run.Cancel(Actor.Human(UserId.New()), Now).Error);
            Assert.Equal(AgentErrors.InvalidTransition, run.Interrupt(Now).Error);
            Assert.Equal(AgentErrors.InvalidTransition, run.Escalate(EscalationKind.Blocked, "again", Now).Error);
            Assert.Equal(AgentErrors.NotRunning, run.AddUsage(Usage(), Now).Error);
            Assert.Equal(status, run.Status);
            Assert.Equal(events, run.DomainEvents.Count);
        }
    }

    [Fact]
    public void ActiveRunsAreNotTerminal()
    {
        Assert.False(Queued().IsTerminal);
        Assert.False(Running().IsTerminal);
    }

    private static List<AgentRun> TerminalRuns()
    {
        var succeeded = Running(AgentRunKind.Analyst);
        Ok(succeeded.Succeed(null, Now));

        var failed = Running();
        Ok(failed.Fail("boom", Now));

        var cancelled = Queued();
        Ok(cancelled.Cancel(Actor.Human(UserId.New()), Now));

        var escalated = Running();
        Ok(Record(escalated, PipelineStage.Planner, StageOutcome.Blocked));

        return [succeeded, failed, cancelled, escalated];
    }
}
