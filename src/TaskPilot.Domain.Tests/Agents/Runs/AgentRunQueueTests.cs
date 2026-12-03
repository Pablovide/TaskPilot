using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Runs;

/// <summary>3.6 C6 / R2: queuing raises AgentRunQueued with the actor who asked for the run.</summary>
public sealed class AgentRunQueueTests
{
    [Fact]
    public void QueueRaisesAgentRunQueuedWithTheRunTaskKindActorAndBudget()
    {
        var taskId = TaskItemId.New();
        var human = Actor.Human(UserId.New());

        var run = AgentRun.Queue(taskId, AgentRunKind.Analyst, 4_000, RunLimits.Default, human, Now).Value;

        var raised = Assert.IsType<AgentRunQueued>(Assert.Single(run.DomainEvents));
        Assert.Equal(run.Id, raised.RunId);
        Assert.Equal(taskId, raised.TaskItemId);
        Assert.Equal(AgentRunKind.Analyst, raised.Kind);
        Assert.Equal(human, raised.Actor);
        Assert.Equal(4_000, raised.TokenBudget);
        Assert.Equal(Now, raised.OccurredAt);
    }

    [Fact]
    public void QueueAcceptsTheAgentAsActor()
    {
        var run = AgentRun.Queue(TaskItemId.New(), AgentRunKind.Pipeline, 10, RunLimits.Default, Actor.Agent(), Now).Value;

        Assert.Equal(Actor.Agent(), Assert.IsType<AgentRunQueued>(Assert.Single(run.DomainEvents)).Actor);
    }

    [Fact]
    public void QueueWithoutActorIsAProgrammingError()
    {
        Assert.Throws<ArgumentNullException>(
            () => AgentRun.Queue(TaskItemId.New(), AgentRunKind.Analyst, 10, RunLimits.Default, null!, Now));
    }

    [Fact]
    public void ANewRunIsActiveHasNoHeartbeatModelTemplateOrCancellationRequest()
    {
        var run = Queued(AgentRunKind.Analyst);

        Assert.True(run.IsActive);
        Assert.Null(run.LastHeartbeatAt);
        Assert.Null(run.Model);
        Assert.Null(run.PromptTemplate);
        Assert.Null(run.CancellationRequestedAt);
        Assert.Null(run.CancellationRequestedBy);
        Assert.False(run.IsCancellationRequested);
        Assert.Null(run.Duration);
    }

    [Fact]
    public void TerminalRunsAreNotActive()
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(run.Fail("x", Now));

        Assert.False(run.IsActive);
    }
}
