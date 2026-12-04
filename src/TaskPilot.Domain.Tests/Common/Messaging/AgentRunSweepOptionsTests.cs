using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Domain.Tests.Common.Messaging;

/// <summary>3.6 C9: sweeper defaults (interval 60 s, queued older than 120 s, heartbeat timeout 60 s).</summary>
public sealed class AgentRunSweepOptionsTests
{
    [Fact]
    public void DefaultsAreTheContractValuesAndValid()
    {
        var options = AgentRunSweepOptions.Default;

        Assert.Equal(TimeSpan.FromSeconds(60), options.Interval);
        Assert.Equal(TimeSpan.FromSeconds(120), options.QueuedOlderThan);
        Assert.Equal(TimeSpan.FromSeconds(60), options.HeartbeatTimeout);
        Assert.Equal(options, new AgentRunSweepOptions());
        Assert.Empty(options.Validate());
    }

    [Fact]
    public void EveryNonPositiveIntervalIsReported()
    {
        var options = new AgentRunSweepOptions(TimeSpan.Zero, TimeSpan.FromSeconds(-1), TimeSpan.Zero);

        Assert.Equal(3, options.Validate().Count);
    }
}
