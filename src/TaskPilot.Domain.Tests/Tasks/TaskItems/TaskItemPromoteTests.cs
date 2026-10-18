using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemPromoteTests
{
    [Fact]
    public void PromoteMovesBacklogToToDoAndAppliesConfirmedScore()
    {
        var task = TaskTestData.NewTask();
        var by = TaskTestData.Human();

        var result = task.PromoteToToDo(TaskTestData.Ready(task.Id, 8), by, TaskTestData.Later);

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

    [Fact]
    public void PromoteWithRoundOfAnotherTaskFails()
    {
        var task = TaskTestData.NewTask();

        var result = task.PromoteToToDo(TaskTestData.Ready(TaskItemId.New()), TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.RoundMismatch, result.Error);
        Assert.Equal(TaskStatus.Backlog, task.Status);
        Assert.Null(task.Score);
        Assert.Empty(task.DomainEvents);
    }

    [Theory]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Review)]
    [InlineData(TaskStatus.Done)]
    public void PromoteOutsideBacklogFails(TaskStatus status)
    {
        var task = TaskTestData.TaskIn(status);
        var scoreBefore = task.Score;

        var result = task.PromoteToToDo(TaskTestData.Ready(task.Id, 13), TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.InvalidTransition, result.Error);
        Assert.Equal(status, task.Status);
        Assert.Equal(scoreBefore, task.Score);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void PromoteWhileBlockedFails()
    {
        var task = TaskTestData.NewTask();
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));

        var result = task.PromoteToToDo(TaskTestData.Ready(task.Id), TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.Blocked, result.Error);
        Assert.Equal(TaskStatus.Backlog, task.Status);
        Assert.Null(task.Score);
    }

    [Fact]
    public void PromoteNullRefinementThrows()
    {
        var task = TaskTestData.NewTask();

        Assert.Throws<ArgumentNullException>(() => task.PromoteToToDo(null!, TaskTestData.Human(), TaskTestData.Now));
    }
}
