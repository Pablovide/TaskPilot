using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Refinement;

/// <summary>F6: only the analyst writes refinement rounds.</summary>
public sealed class PipelineRefinementInvariantTests
{
    // DECISION (ADR 0139): a dependency check, not a pipeline run over fakes: without the repository no type can store a round,
    // whatever the scenario.
    [Fact]
    public void PipelineRunNeverCreatesRefinementRound()
    {
        var holders = typeof(AnalystRunQueuer).Assembly.GetTypes()
            .Where(t => t.GetConstructors().SelectMany(c => c.GetParameters())
                .Any(p => p.ParameterType == typeof(IRefinementRoundRepository)))
            .Select(t => t.Namespace!)
            .ToList();

        Assert.Contains("TaskPilot.Domain.Agents.Analyst", holders);
        Assert.DoesNotContain(holders, n =>
            n.StartsWith("TaskPilot.Domain.Agents.Pipeline", StringComparison.Ordinal)
            || n.StartsWith("TaskPilot.Domain.Agents.Handover", StringComparison.Ordinal)
            || n.StartsWith("TaskPilot.Domain.Agents.Choreography", StringComparison.Ordinal));
    }
}
