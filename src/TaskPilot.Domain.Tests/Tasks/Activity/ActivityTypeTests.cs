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
        Assert.Contains(nameof(ActivityType.AgentRunQueued), names);
    }

    [Theory]
    [InlineData(ActivityType.TaskCreated, 0)]
    [InlineData(ActivityType.StatusChanged, 1)]
    [InlineData(ActivityType.Assigned, 2)]
    [InlineData(ActivityType.Reassigned, 3)]
    [InlineData(ActivityType.Blocked, 4)]
    [InlineData(ActivityType.Unblocked, 5)]
    [InlineData(ActivityType.CommentAdded, 6)]
    [InlineData(ActivityType.RefinementEvaluated, 7)]
    [InlineData(ActivityType.AgentRunStarted, 8)]
    [InlineData(ActivityType.AgentRunFinished, 9)]
    [InlineData(ActivityType.DetailsEdited, 10)]
    [InlineData(ActivityType.CommentEdited, 11)]
    [InlineData(ActivityType.AttachmentAdded, 12)]
    [InlineData(ActivityType.LinkAdded, 13)]
    [InlineData(ActivityType.LinkRemoved, 14)]
    [InlineData(ActivityType.AgentRunQueued, 15)]
    [InlineData(ActivityType.AgentStageCompleted, 16)]
    [InlineData(ActivityType.AgentHandover, 17)]
    [InlineData(ActivityType.SummaryAdded, 18)]
    [InlineData(ActivityType.AttachmentRemoved, 19)]
    [InlineData(ActivityType.AgentRunRetried, 20)]
    [InlineData(ActivityType.Unassigned, 21)]
    [InlineData(ActivityType.RepositorySyncRequested, 22)]
    [InlineData(ActivityType.AgentChangesDelivered, 23)]
    [InlineData(ActivityType.AgentDeliveryFailed, 24)]
    public void EveryMemberKeepsItsStoredInteger(ActivityType type, int expected)
    {
        Assert.Equal(expected, (int)type);
    }

    [Fact]
    public void ThereAreExactlyTwentyFiveMembers()
    {
        Assert.Equal(25, Enum.GetValues<ActivityType>().Length);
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
