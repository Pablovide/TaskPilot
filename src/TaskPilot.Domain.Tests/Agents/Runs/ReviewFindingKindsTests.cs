using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Runs;

public sealed class ReviewFindingKindsTests
{
    [Fact]
    public void KindsAreFlagsWithNoneDesignPatternOther()
    {
        Assert.NotNull(Attribute.GetCustomAttribute(typeof(ReviewFindingKinds), typeof(FlagsAttribute)));
        Assert.Equal(["None", "Design", "Pattern", "Other"], Enum.GetNames<ReviewFindingKinds>());
    }

    [Fact]
    public void KindsDoNotOverlap()
    {
        var combined = ReviewFindingKinds.Design | ReviewFindingKinds.Pattern | ReviewFindingKinds.Other;

        Assert.Equal(7, (int)combined);
        Assert.Equal(ReviewFindingKinds.None, ReviewFindingKinds.Design & ReviewFindingKinds.Pattern);
    }

    [Fact]
    public void PipelineStagesFollowThePlannerToTesterOrder()
    {
        Assert.Equal(
            [PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer, PipelineStage.Reviewer, PipelineStage.Tester],
            Enum.GetValues<PipelineStage>());
    }

    [Fact]
    public void RunStatusesAreTheSixSpecifiedStates()
    {
        Assert.Equal(
            ["Queued", "Running", "Succeeded", "Failed", "Escalated", "Cancelled"],
            Enum.GetNames<AgentRunStatus>());
    }
}
