using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Runs;

/// <summary>3.6 C9: executor settings with the defaults of R2-R5.</summary>
public sealed class AgentRuntimeOptionsTests
{
    [Fact]
    public void DefaultsAreTheContractValuesAndValid()
    {
        var options = AgentRuntimeOptions.Default;

        Assert.Equal(TimeSpan.FromSeconds(900), options.RunTimeout);
        Assert.Equal(TimeSpan.FromSeconds(15), options.Heartbeat);
        Assert.Equal(TimeSpan.FromSeconds(2), options.CancellationPoll);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(8)], options.ProviderRetryDelays);
        Assert.Empty(options.Validate());
    }

    [Fact]
    public void DefaultsFitTwoHeartbeatsInTheSweepTimeout()
    {
        Assert.Empty(AgentRuntimeOptions.Default.ValidateAgainst(TaskPilot.Domain.Common.Messaging.AgentRunSweepOptions.Default));
    }

    [Theory]
    [InlineData(60, 60)]
    [InlineData(31, 60)]
    [InlineData(15, 20)]
    public void AHeartbeatTooCloseToTheSweepTimeoutIsReported(int heartbeatSeconds, int timeoutSeconds)
    {
        // Review 1 R1-07: Heartbeat x 2 must not exceed the sweeper's heartbeat timeout.
        var options = AgentRuntimeOptions.Default with { Heartbeat = TimeSpan.FromSeconds(heartbeatSeconds) };
        var sweep = new TaskPilot.Domain.Common.Messaging.AgentRunSweepOptions(
            TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(120), TimeSpan.FromSeconds(timeoutSeconds));

        var problem = Assert.Single(options.ValidateAgainst(sweep));
        Assert.Contains("Heartbeat x 2", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void ExactlyTwoHeartbeatsPerTimeoutIsAccepted()
    {
        var options = AgentRuntimeOptions.Default with { Heartbeat = TimeSpan.FromSeconds(30) };

        Assert.Empty(options.ValidateAgainst(TaskPilot.Domain.Common.Messaging.AgentRunSweepOptions.Default));
    }

    [Fact]
    public void NonPositiveIntervalsAreReported()
    {
        var options = new AgentRuntimeOptions { RunTimeout = TimeSpan.Zero, Heartbeat = TimeSpan.FromSeconds(-1), CancellationPoll = TimeSpan.Zero };

        var problems = options.Validate();

        Assert.Contains(problems, p => p.StartsWith("RunTimeout", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("Heartbeat", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("CancellationPoll", StringComparison.Ordinal));
    }

    [Fact]
    public void AHeartbeatNotShorterThanTheTimeoutIsReported()
    {
        var options = new AgentRuntimeOptions { RunTimeout = TimeSpan.FromSeconds(10), Heartbeat = TimeSpan.FromSeconds(10) };

        Assert.Single(options.Validate());
    }

    [Fact]
    public void NegativeOrMissingRetryDelaysAreReported()
    {
        Assert.Single(new AgentRuntimeOptions { ProviderRetryDelays = [TimeSpan.FromSeconds(-1)] }.Validate());
        Assert.Single(new AgentRuntimeOptions { ProviderRetryDelays = null! }.Validate());
        Assert.Empty(new AgentRuntimeOptions { ProviderRetryDelays = [] }.Validate());
    }
}
