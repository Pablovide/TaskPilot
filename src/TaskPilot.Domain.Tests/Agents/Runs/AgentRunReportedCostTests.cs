using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tests.Agents.Runtime;

namespace TaskPilot.Domain.Tests.Agents.Runs;

/// <summary>ADR 0147: the run accumulates the cost its provider reported.</summary>
public sealed class AgentRunReportedCostTests
{
    private readonly RuntimeHarness _h = new();

    private static TokenUsage Usage() => TokenUsage.Create(10, 5).Value;

    [Fact]
    public void AddUsageAccumulatesReportedCost()
    {
        var run = _h.Running();

        Assert.True(run.AddUsage(Usage(), "m", 0.10m, _h.Now()).IsSuccess);
        Assert.True(run.AddUsage(Usage(), "m", null, _h.Now()).IsSuccess);
        Assert.True(run.AddUsage(Usage(), "m", -1m, _h.Now()).IsSuccess);
        Assert.True(run.AddUsage(Usage(), "m", 0.05m, _h.Now()).IsSuccess);

        Assert.Equal(0.15m, run.ReportedCostUsd);
    }

    [Fact]
    public void AddUsageWithoutReportedCostKeepsNull()
    {
        var run = _h.Running();

        Assert.True(run.AddUsage(Usage(), _h.Now()).IsSuccess);
        Assert.True(run.AddUsage(Usage(), "m", _h.Now()).IsSuccess);

        Assert.Null(run.ReportedCostUsd);
    }
}
