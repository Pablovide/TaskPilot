using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemManualPromotionTests
{
    private static Score Points(int value = 5) => Score.Create(value).Value;

    [Fact]
    public void PromoteManuallyMovesBacklogToToDoSetsScoreAndRaisesStatusChanged()
    {
        var task = TaskTestData.NewTask();
        var by = TaskTestData.Human();

        var result = task.PromoteManually(Points(8), by, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.ToDo, task.Status);
        Assert.Equal(8, task.Score!.Value.Value);
        Assert.Equal(TaskTestData.Later, task.UpdatedAt);
        var changed = Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents));
        Assert.Equal(TaskStatus.Backlog, changed.From);
        Assert.Equal(TaskStatus.ToDo, changed.To);
        Assert.Equal(by, changed.ChangedBy);
        Assert.Equal(TaskTestData.Later, changed.OccurredAt);
    }

    [Theory]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Review)]
    [InlineData(TaskStatus.Done)]
    public void PromoteManuallyOutsideBacklogFails(TaskStatus status)
    {
        var task = TaskTestData.TaskIn(status);
        var scoreBefore = task.Score;

        var result = task.PromoteManually(Points(13), TaskTestData.Human(), TaskTestData.Later);

        Assert.Equal(TaskErrors.InvalidTransition, result.Error);
        Assert.Equal(status, task.Status);
        Assert.Equal(scoreBefore, task.Score);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void PromoteManuallyByTheAgentFails()
    {
        var task = TaskTestData.NewTask();

        var result = task.PromoteManually(Points(), TaskTestData.Agent, TaskTestData.Later);

        Assert.Equal(TaskErrors.ManualPromotionRequiresHuman, result.Error);
        Assert.Equal(TaskStatus.Backlog, task.Status);
        Assert.Null(task.Score);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void PromoteManuallyWhileBlockedFails()
    {
        var task = TaskTestData.NewTask();
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));
        task.ClearDomainEvents();

        var result = task.PromoteManually(Points(), TaskTestData.Human(), TaskTestData.Later);

        Assert.Equal(TaskErrors.Blocked, result.Error);
        Assert.Equal(TaskStatus.Backlog, task.Status);
        Assert.Null(task.Score);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void StatusIsCheckedBeforeActorAndActorBeforeBlock()
    {
        var done = TaskTestData.TaskIn(TaskStatus.Done);
        Assert.Equal(TaskErrors.InvalidTransition, done.PromoteManually(Points(), TaskTestData.Agent, TaskTestData.Now).Error);

        var blocked = TaskTestData.NewTask();
        TaskTestData.AssertSuccess(blocked.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));
        Assert.Equal(
            TaskErrors.ManualPromotionRequiresHuman,
            blocked.PromoteManually(Points(), TaskTestData.Agent, TaskTestData.Now).Error);
    }

    [Fact]
    public void PromoteManuallyRequiresAnActor()
    {
        Assert.Throws<ArgumentNullException>(() => TaskTestData.NewTask().PromoteManually(Points(), null!, TaskTestData.Now));
    }
}
