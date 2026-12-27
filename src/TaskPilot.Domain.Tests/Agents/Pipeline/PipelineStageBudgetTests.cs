using TaskPilot.Domain.Agents.Pipeline;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

/// <summary>The stage budget split by profile (C22, ADR 0162).</summary>
public sealed class PipelineStageBudgetTests
{
    [Fact]
    public void MinimalBudgetWeightsAreUnchanged()
    {
        const PipelineProfile minimal = PipelineProfile.Minimal;
        Assert.Equal((30, 100), (PipelineStageBudget.Weight(PipelineStage.Planner, minimal), PipelineStageBudget.RemainingWeight(PipelineStage.Planner, minimal)));
        Assert.Equal((50, 70), (PipelineStageBudget.Weight(PipelineStage.Implementer, minimal), PipelineStageBudget.RemainingWeight(PipelineStage.Implementer, minimal)));
        Assert.Equal((20, 20), (PipelineStageBudget.Weight(PipelineStage.Reviewer, minimal), PipelineStageBudget.RemainingWeight(PipelineStage.Reviewer, minimal)));

        // Fresh run: planner 30 of 100; then implementer 50 of 70; reviewer gets the rest of the loop.
        Assert.Equal(30_000, PipelineStageBudget.CallBudget(100_000, 0, PipelineStage.Planner, minimal));
        Assert.Equal(50_000, PipelineStageBudget.CallBudget(100_000, 30_000, PipelineStage.Implementer, minimal));
        Assert.Equal(20_000, PipelineStageBudget.CallBudget(100_000, 80_000, PipelineStage.Reviewer, minimal));

        // A loop rebalances over implementer + reviewer; nothing left still gives 1 (the helper then escalates).
        Assert.Equal(5_000, PipelineStageBudget.CallBudget(10_000, 3_000, PipelineStage.Implementer, minimal));
        Assert.Equal(1, PipelineStageBudget.CallBudget(1000, 1000, PipelineStage.Reviewer, minimal));
        Assert.Equal(1, PipelineStageBudget.PromptBudget(1000, 1500));
        Assert.Equal(500, PipelineStageBudget.PromptBudget(2000, 1500));
    }

    [Theory]
    [InlineData(PipelineStage.Planner, 20, 100)]
    [InlineData(PipelineStage.Architect, 15, 80)]
    [InlineData(PipelineStage.Implementer, 40, 65)]
    [InlineData(PipelineStage.Reviewer, 15, 25)]
    [InlineData(PipelineStage.Tester, 10, 10)]
    public void FullBudgetSharesTheRemainderOverTheStagesStillExpected(PipelineStage stage, int weight, int remaining)
    {
        const PipelineProfile full = PipelineProfile.Full;
        Assert.Equal(weight, PipelineStageBudget.Weight(stage, full));
        Assert.Equal(remaining, PipelineStageBudget.RemainingWeight(stage, full));
        Assert.Equal(60_000 * weight / remaining, PipelineStageBudget.CallBudget(100_000, 40_000, stage, full));
        Assert.Equal(1, PipelineStageBudget.CallBudget(1000, 1200, stage, full));
    }

    [Fact]
    public void StageOutsideTheProfileHasNoBudget()
    {
        foreach (var stage in new[] { PipelineStage.Architect, PipelineStage.Tester })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => PipelineStageBudget.Weight(stage, PipelineProfile.Minimal));
            Assert.Throws<ArgumentOutOfRangeException>(() => PipelineStageBudget.RemainingWeight(stage, PipelineProfile.Minimal));
            Assert.Throws<ArgumentOutOfRangeException>(() => PipelineStageBudget.CallBudget(1000, 0, stage, PipelineProfile.Minimal));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => PipelineStageBudget.Weight((PipelineStage)9, PipelineProfile.Full));
        Assert.Throws<ArgumentOutOfRangeException>(() => PipelineStageBudget.Weight(PipelineStage.Planner, (PipelineProfile)9));
    }
}
