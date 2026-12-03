using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Runs;

/// <summary>3.6 R5 / C6: the executor's heartbeat that the sweeper reads.</summary>
public sealed class AgentRunHeartbeatTests
{
    [Fact]
    public void StartSetsTheHeartbeat()
    {
        var run = Queued(AgentRunKind.Analyst);

        Ok(run.Start(Now.AddSeconds(5)));

        Assert.Equal(Now.AddSeconds(5), run.LastHeartbeatAt);
    }

    [Fact]
    public void HeartbeatMovesLastHeartbeatAtWhileRunning()
    {
        var run = Running(AgentRunKind.Analyst);

        Ok(run.Heartbeat(Now.AddSeconds(15)));

        Assert.Equal(Now.AddSeconds(15), run.LastHeartbeatAt);
        Assert.Empty(run.DomainEvents);
    }

    [Fact]
    public void HeartbeatOnAQueuedRunFailsWithNotRunning()
    {
        var run = Queued(AgentRunKind.Analyst);

        Assert.Equal(AgentErrors.NotRunning, run.Heartbeat(Now).Error);
        Assert.Null(run.LastHeartbeatAt);
    }

    [Fact]
    public void HeartbeatOnATerminalRunFailsAndKeepsTheLastValue()
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(run.Succeed(null, Now.AddSeconds(3)));

        Assert.Equal(AgentErrors.NotRunning, run.Heartbeat(Now.AddMinutes(1)).Error);
        Assert.Equal(Now, run.LastHeartbeatAt);
    }

    [Fact]
    public void InterruptBackToQueuedClearsTheHeartbeat()
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(run.Heartbeat(Now.AddSeconds(15)));

        Ok(run.Interrupt(Now.AddMinutes(2)));

        Assert.Equal(AgentRunStatus.Queued, run.Status);
        Assert.Null(run.LastHeartbeatAt);
        Assert.Equal(Now, run.QueuedAt);
    }

    [Fact]
    public void DurationIsFinishedMinusStarted()
    {
        var run = Queued(AgentRunKind.Analyst);
        Ok(run.Start(Now.AddSeconds(10)));
        Assert.Null(run.Duration);

        Ok(run.Succeed(null, Now.AddSeconds(52)));

        Assert.Equal(TimeSpan.FromSeconds(42), run.Duration);
    }
}
