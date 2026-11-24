using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Activity;

namespace TaskPilot.Domain.Tests.Tasks.Activity;

public class ActivityEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateStoresAllFields()
    {
        var taskId = TaskItemId.New();
        var actor = Actor.Human(UserId.New());
        var usage = TokenUsage.Create(10, 20).Value;

        var result = ActivityEntry.Create(taskId, actor, ActivityType.AgentRunFinished, "{\"ok\":true}", usage, Now);

        Assert.True(result.IsSuccess);
        var entry = result.Value;
        Assert.NotEqual(default, entry.Id);
        Assert.Equal(taskId, entry.TaskItemId);
        Assert.Equal(actor, entry.Actor);
        Assert.Equal(ActivityType.AgentRunFinished, entry.Type);
        Assert.Equal("{\"ok\":true}", entry.Data);
        Assert.Equal(usage, entry.TokenUsage);
        Assert.Equal(Now, entry.OccurredAt);
    }

    [Fact]
    public void CreateAllowsMissingTokenUsage()
    {
        var entry = ActivityEntry.Create(TaskItemId.New(), Actor.Agent(), ActivityType.CommentAdded, "{}", null, Now).Value;

        Assert.Null(entry.TokenUsage);
    }

    [Fact]
    public void CreateRaisesNoDomainEvents()
    {
        var entry = ActivityEntry.Create(TaskItemId.New(), Actor.Agent(), ActivityType.TaskCreated, "{}", null, Now).Value;

        Assert.Empty(entry.DomainEvents);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void CreateWithoutDataFails(string? data)
    {
        var result = ActivityEntry.Create(TaskItemId.New(), Actor.Agent(), ActivityType.TaskCreated, data, null, Now);

        Assert.Equal(TaskErrors.ActivityDataRequired, result.Error);
    }

    [Fact]
    public void CreateWithUnknownTypeThrows()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ActivityEntry.Create(TaskItemId.New(), Actor.Agent(), (ActivityType)99, "{}", null, Now));
    }

    [Fact]
    public void CreateWithNullActorThrows()
    {
        Assert.Throws<ArgumentNullException>(
            () => ActivityEntry.Create(TaskItemId.New(), null!, ActivityType.TaskCreated, "{}", null, Now));
    }

    [Fact]
    public void ExistingFactoryLeavesModelAndCostEmpty()
    {
        var entry = ActivityEntry.Create(TaskItemId.New(), Actor.Agent(), ActivityType.CommentAdded, "{}", null, Now).Value;

        Assert.Null(entry.Model);
        Assert.Null(entry.EstimatedCostUsd);
    }

    [Fact]
    public void OverloadStoresModelAndCost()
    {
        var entry = ActivityEntry.Create(
            TaskItemId.New(), Actor.Agent(), ActivityType.AgentRunFinished, "{}", null, "qwen2.5:3b", 0m, Now).Value;

        Assert.Equal("qwen2.5:3b", entry.Model);
        Assert.Equal(0m, entry.EstimatedCostUsd);
    }

    [Fact]
    public void OverloadAcceptsAPositiveCostAndNoModel()
    {
        var entry = ActivityEntry.Create(
            TaskItemId.New(), Actor.Agent(), ActivityType.AgentRunFinished, "{}", null, null, 0.012345m, Now).Value;

        Assert.Null(entry.Model);
        Assert.Equal(0.012345m, entry.EstimatedCostUsd);
    }

    [Fact]
    public void ModelOfTheMaximumLengthIsAccepted()
    {
        var result = ActivityEntry.Create(
            TaskItemId.New(), Actor.Agent(), ActivityType.AgentRunFinished, "{}", null, new string('m', 200), null, Now);

        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("TOO_LONG")]
    public void InvalidModelFails(string model)
    {
        var value = model == "TOO_LONG" ? new string('m', 201) : model;

        var result = ActivityEntry.Create(
            TaskItemId.New(), Actor.Agent(), ActivityType.AgentRunFinished, "{}", null, value, null, Now);

        Assert.Equal(TaskErrors.ActivityModelInvalid, result.Error);
    }

    [Fact]
    public void NegativeOrOutOfRangeCostFails()
    {
        var negative = ActivityEntry.Create(
            TaskItemId.New(), Actor.Agent(), ActivityType.AgentRunFinished, "{}", null, null, -0.000001m, Now);
        var tooBig = ActivityEntry.Create(
            TaskItemId.New(), Actor.Agent(), ActivityType.AgentRunFinished, "{}", null, null, 1_000_000_000_000m, Now);

        Assert.Equal(TaskErrors.ActivityCostInvalid, negative.Error);
        Assert.Equal(TaskErrors.ActivityCostInvalid, tooBig.Error);
    }

    [Fact]
    public void OverloadKeepsTheDataAndActorRules()
    {
        Assert.Equal(
            TaskErrors.ActivityDataRequired,
            ActivityEntry.Create(TaskItemId.New(), Actor.Agent(), ActivityType.AgentRunFinished, " ", null, "m", 0m, Now).Error);
        Assert.Throws<ArgumentNullException>(
            () => ActivityEntry.Create(TaskItemId.New(), null!, ActivityType.AgentRunFinished, "{}", null, "m", 0m, Now));
    }

    [Fact]
    public void EntryExposesNoPublicSetters()
    {
        var setters = typeof(ActivityEntry).GetProperties()
            .Where(p => p.SetMethod is { IsPublic: true });

        Assert.Empty(setters);
    }

    [Fact]
    public void EntriesHaveDistinctIds()
    {
        var first = ActivityEntry.Create(TaskItemId.New(), Actor.Agent(), ActivityType.TaskCreated, "{}", null, Now).Value;
        var second = ActivityEntry.Create(TaskItemId.New(), Actor.Agent(), ActivityType.TaskCreated, "{}", null, Now).Value;

        Assert.NotEqual(first, second);
    }
}
