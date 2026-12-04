using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Runs;

public sealed class AgentRunStatusEventTests
{
    private static AgentRunStatusChanged Single(AgentRun run) =>
        Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents));

    [Fact]
    public void QueuingRaisesOnlyTheQueuedEventAndNoStatusChange()
    {
        var run = AgentRun.Queue(TaskItemId.New(), AgentRunKind.Analyst, 500, RunLimits.Default, Actor.Agent(), Now).Value;

        Assert.IsType<AgentRunQueued>(Assert.Single(run.DomainEvents));
        Assert.DoesNotContain(run.DomainEvents, e => e is AgentRunStatusChanged);
    }

    [Fact]
    public void StartRaisesQueuedToRunningByTheAgent()
    {
        var run = Queued(AgentRunKind.Analyst);

        Ok(run.Start(Now.AddMinutes(1)));

        var raised = Single(run);
        Assert.Equal((run.Id, run.TaskItemId, AgentRunKind.Analyst), (raised.RunId, raised.TaskItemId, raised.Kind));
        Assert.Equal((AgentRunStatus.Queued, AgentRunStatus.Running), (raised.From, raised.To));
        Assert.Equal(Actor.Agent(), raised.Actor);
        Assert.Equal(TokenUsage.Zero, raised.TokenUsage);
        Assert.Equal(Now.AddMinutes(1), raised.OccurredAt);
    }

    [Fact]
    public void SucceedRaisesRunningToSucceededWithTheAccumulatedUsage()
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(run.AddUsage(Usage(10, 5), Now));

        Ok(run.Succeed(null, Now.AddMinutes(2)));

        var raised = Single(run);
        Assert.Equal((AgentRunStatus.Running, AgentRunStatus.Succeeded), (raised.From, raised.To));
        Assert.Equal(15, raised.TokenUsage.Total);
        Assert.Equal(Now.AddMinutes(2), run.FinishedAt);
    }

    [Fact]
    public void FailRaisesRunningToFailed()
    {
        var run = Running();

        Ok(run.Fail("boom", Now));

        Assert.Equal((AgentRunStatus.Running, AgentRunStatus.Failed), (Single(run).From, Single(run).To));
    }

    [Fact]
    public void EscalateRaisesRunningToEscalated()
    {
        var run = Running();

        Ok(run.Escalate(EscalationKind.Blocked, "needs a human", Now));

        Assert.Equal((AgentRunStatus.Running, AgentRunStatus.Escalated), (Single(run).From, Single(run).To));
    }

    [Fact]
    public void CancelRaisesToCancelledByTheGivenActor()
    {
        var run = Queued();
        var by = Actor.Human(UserId.New());

        Ok(run.Cancel(by, Now));

        var raised = Single(run);
        Assert.Equal((AgentRunStatus.Queued, AgentRunStatus.Cancelled), (raised.From, raised.To));
        Assert.Equal(by, raised.Actor);
    }

    [Fact]
    public void FailedTransitionRaisesNoEvent()
    {
        var run = Queued();

        Assert.True(run.Fail("too early", Now).IsFailure);
        Assert.True(run.Succeed(null, Now).IsFailure);

        Assert.Empty(run.DomainEvents);
    }

    [Fact]
    public void OnlyASucceededPipelineRunHasAProposal()
    {
        var succeeded = CompletedPipeline();
        var proposal = Proposal();
        Ok(succeeded.Succeed(proposal, Now));

        var failed = Running();
        Ok(failed.Fail("boom", Now));
        var escalated = Running();
        Ok(escalated.Escalate(EscalationKind.Blocked, "stuck", Now));
        var cancelled = Running();
        Ok(cancelled.Cancel(Actor.Agent(), Now));
        var running = CompletedPipeline();

        Assert.Same(proposal, succeeded.Proposal);
        Assert.All(new[] { failed, escalated, cancelled, running }, run => Assert.Null(run.Proposal));
    }
}
