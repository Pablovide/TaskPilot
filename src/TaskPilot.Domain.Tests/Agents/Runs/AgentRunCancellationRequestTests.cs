using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Runs;

/// <summary>3.6 C5 / R5: CancelAgentRun asks; a Queued run is cancelled at once, a Running run is cancelled by the executor.</summary>
public sealed class AgentRunCancellationRequestTests
{
    private static readonly UserId Requester = UserId.New();

    [Fact]
    public void RequestOnAQueuedRunCancelsItAtOnceByTheHuman()
    {
        var run = Queued(AgentRunKind.Analyst);
        var at = Now.AddSeconds(4);

        Ok(run.RequestCancellation(Requester, at));

        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
        Assert.Equal(at, run.FinishedAt);
        Assert.Equal(at, run.CancellationRequestedAt);
        Assert.Equal(Requester, run.CancellationRequestedBy);
        var raised = Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents));
        Assert.Equal((AgentRunStatus.Queued, AgentRunStatus.Cancelled), (raised.From, raised.To));
        Assert.Equal(Actor.Human(Requester), raised.Actor);
    }

    [Fact]
    public void RequestOnARunningRunRecordsItAndKeepsTheRunRunning()
    {
        var run = Running(AgentRunKind.Analyst);
        var at = Now.AddSeconds(8);

        Ok(run.RequestCancellation(Requester, at));

        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.True(run.IsActive);
        Assert.True(run.IsCancellationRequested);
        Assert.Equal(at, run.CancellationRequestedAt);
        Assert.Equal(Requester, run.CancellationRequestedBy);
        Assert.Null(run.FinishedAt);
        Assert.Empty(run.DomainEvents);
    }

    [Fact]
    public void ASecondRequestIsAnIdempotentSuccessThatKeepsTheFirst()
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(run.RequestCancellation(Requester, Now.AddSeconds(1)));

        var again = run.RequestCancellation(UserId.New(), Now.AddSeconds(9));

        Assert.True(again.IsSuccess);
        Assert.Equal(Now.AddSeconds(1), run.CancellationRequestedAt);
        Assert.Equal(Requester, run.CancellationRequestedBy);
        Assert.Equal(AgentRunStatus.Running, run.Status);
    }

    [Theory]
    [InlineData(AgentRunStatus.Succeeded)]
    [InlineData(AgentRunStatus.Failed)]
    [InlineData(AgentRunStatus.Escalated)]
    [InlineData(AgentRunStatus.Cancelled)]
    public void RequestOnATerminalRunFailsWithRunNotActive(AgentRunStatus terminal)
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(terminal switch
        {
            AgentRunStatus.Succeeded => run.Succeed(null, Now),
            AgentRunStatus.Failed => run.Fail("x", Now),
            AgentRunStatus.Escalated => run.Escalate(EscalationKind.Blocked, "x", Now),
            _ => run.Cancel(Actor.Agent(), Now),
        });
        run.ClearDomainEvents();

        var result = run.RequestCancellation(Requester, Now);

        Assert.Equal(AgentErrors.RunNotActive, result.Error);
        Assert.Null(run.CancellationRequestedAt);
        Assert.Empty(run.DomainEvents);
    }

    [Fact]
    public void RequestWithoutAUserFails()
    {
        var run = Running(AgentRunKind.Analyst);

        Assert.Equal(AgentErrors.UserRequired, run.RequestCancellation(default, Now).Error);
        Assert.False(run.IsCancellationRequested);
    }

    [Fact]
    public void TheExecutorFinishesARequestedCancellationAsTheHuman()
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(run.RequestCancellation(Requester, Now));

        Ok(run.Cancel(Actor.Human(run.CancellationRequestedBy!.Value), Now.AddSeconds(2)));

        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
        Assert.Equal(Actor.Human(Requester), Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents)).Actor);
    }

    [Fact]
    public void UsageIsStillAddedWhileARequestIsPending()
    {
        var run = Running(AgentRunKind.Analyst, 1_000);
        Ok(run.RequestCancellation(Requester, Now));

        Ok(run.AddUsage(Usage(10, 5), "llama3", Now));

        Assert.Equal(15, run.TokenUsage.Total);
    }

    [Fact]
    public void InterruptCancelsInsteadOfRequeuingARunWithAPendingRequest()
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(run.RequestCancellation(Requester, Now));

        Ok(run.Interrupt(Now.AddMinutes(2)));

        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
        Assert.Equal(Now.AddMinutes(2), run.FinishedAt);
        var raised = Assert.IsType<AgentRunStatusChanged>(Assert.Single(run.DomainEvents));
        Assert.Equal((AgentRunStatus.Running, AgentRunStatus.Cancelled), (raised.From, raised.To));
        Assert.Equal(Actor.Human(Requester), raised.Actor);
    }
}
