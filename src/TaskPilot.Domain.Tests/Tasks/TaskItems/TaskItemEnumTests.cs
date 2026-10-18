using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemEnumTests
{
    [Fact]
    public void StatusesAreTheFiveFixedColumnsInBoardOrder()
    {
        Assert.Equal(["Backlog", "ToDo", "Doing", "Review", "Done"], Enum.GetNames<TaskStatus>());
    }

    [Fact]
    public void LinkTypesAreRelatesToBlocksAndDependsOnWithRelatesToAsDefault()
    {
        Assert.Equal(["RelatesTo", "Blocks", "DependsOn"], Enum.GetNames<LinkType>());
        Assert.Equal(LinkType.RelatesTo, default);
    }

    [Fact]
    public void CheckpointKindsAreDecisionProgressAndBlocker()
    {
        Assert.Equal(["Decision", "Progress", "Blocker"], Enum.GetNames<CheckpointKind>());
    }

    [Fact]
    public void SummaryOutcomesAreCompletedPartialAndFailed()
    {
        Assert.Equal(["Completed", "Partial", "Failed"], Enum.GetNames<SummaryOutcome>());
    }
}
