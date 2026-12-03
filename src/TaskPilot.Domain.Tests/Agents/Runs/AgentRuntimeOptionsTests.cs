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
