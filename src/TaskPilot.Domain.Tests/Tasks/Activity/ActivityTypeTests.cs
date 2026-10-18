using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.Activity;

namespace TaskPilot.Domain.Tests.Tasks.Activity;

public class ActivityTypeTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public static TheoryData<ActivityType> AllTypes()
    {
        var data = new TheoryData<ActivityType>();
        foreach (var type in Enum.GetValues<ActivityType>())
        {
            data.Add(type);
        }

        return data;
    }

    [Fact]
    public void TypesCoverCreationStatusAssignmentCommentRefinementAndAgentRunEvents()
    {
        var names = Enum.GetNames<ActivityType>();

        Assert.Contains(nameof(ActivityType.TaskCreated), names);
        Assert.Contains(nameof(ActivityType.StatusChanged), names);
        Assert.Contains(nameof(ActivityType.Assigned), names);
        Assert.Contains(nameof(ActivityType.Reassigned), names);
        Assert.Contains(nameof(ActivityType.CommentAdded), names);
        Assert.Contains(nameof(ActivityType.RefinementEvaluated), names);
        Assert.Contains(nameof(ActivityType.AgentRunStarted), names);
        Assert.Contains(nameof(ActivityType.AgentRunFinished), names);
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void EveryTypeCanBeRecorded(ActivityType type)
    {
        var result = ActivityEntry.Create(TaskItemId.New(), Actor.Agent(), type, "{}", null, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(type, result.Value.Type);
    }

    [Fact]
    public void EntryHasNoPublicConstructorSoTheFactoryIsTheOnlyWayIn()
    {
        Assert.Empty(typeof(ActivityEntry).GetConstructors());
    }
}
