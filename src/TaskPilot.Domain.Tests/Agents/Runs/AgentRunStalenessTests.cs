using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Runs;

/// <summary>
/// 3.6 C6: the predicate behind IAgentRunRepository.GetStaleAsync, checked as a pure function (the live SQL test needs the
/// lead's migration; the translation is checked in Api.Tests).
/// </summary>
public sealed class AgentRunStalenessTests
{
    private static readonly DateTimeOffset QueuedBefore = Now.AddMinutes(10);
    private static readonly DateTimeOffset HeartbeatBefore = Now.AddMinutes(10);

    private static bool IsStale(AgentRun run) =>
        AgentRunStaleness.Predicate(QueuedBefore, HeartbeatBefore).Compile()(run);

    [Fact]
    public void AQueuedRunOlderThanTheThresholdIsStale()
    {
        Assert.True(IsStale(Queued(AgentRunKind.Analyst)));
    }

    [Fact]
    public void AQueuedRunAtOrAfterTheThresholdIsNotStale()
    {
        var run = Queued(AgentRunKind.Analyst);

        Assert.False(AgentRunStaleness.Predicate(Now, Now).Compile()(run));
    }

    [Fact]
    public void ARunningRunWithAnOldHeartbeatIsStale()
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(run.Heartbeat(Now.AddMinutes(9)));

        Assert.True(IsStale(run));
    }

    [Fact]
    public void ARunningRunWithAFreshHeartbeatIsNotStaleEvenIfItStartedLongAgo()
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(run.Heartbeat(Now.AddMinutes(11)));

        Assert.False(IsStale(run));
    }

    [Fact]
    public void AFreshlyStartedRunCountsFromItsStart()
    {
        var run = AgentRun.Queue(
            TaskItemId.New(), AgentRunKind.Analyst, 100, RunLimits.Default, Actor.Agent(), Now).Value;
        Ok(run.Start(Now.AddMinutes(20)));

        Assert.False(IsStale(run));
        Assert.True(AgentRunStaleness.Predicate(Now, Now.AddMinutes(21)).Compile()(run));
    }

    [Fact]
    public void TerminalRunsAreNeverStale()
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(run.Fail("x", Now));

        Assert.False(AgentRunStaleness.Predicate(DateTimeOffset.MaxValue, DateTimeOffset.MaxValue).Compile()(run));
    }
}
