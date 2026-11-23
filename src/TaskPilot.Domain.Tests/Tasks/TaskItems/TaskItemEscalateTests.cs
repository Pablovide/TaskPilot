using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemEscalateTests
{
    [Theory]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Review)]
    public void EscalateMovesToBacklogKeepingAssigneeAndScore(TaskStatus status)
    {
        var assignee = TaskTestData.Human();
        var task = TaskTestData.TaskIn(status, assignee);
        if (task.Assignee is null)
        {
            TaskTestData.AssertSuccess(task.Assign(assignee, assignee, TaskTestData.Now));
            task.ClearDomainEvents();
        }

        var score = task.Score;
        var by = TaskTestData.Agent;

        var result = task.EscalateForMissingContext(by, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Backlog, task.Status);
        Assert.Equal(assignee, task.Assignee);
        Assert.Equal(score, task.Score);
        var changed = Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents));
        Assert.Equal((status, TaskStatus.Backlog), (changed.From, changed.To));
        Assert.Equal(by, changed.ChangedBy);
    }

    [Theory]
    [InlineData(TaskStatus.Backlog)]
    [InlineData(TaskStatus.Done)]
    public void EscalateFromBacklogOrDoneFails(TaskStatus status)
    {
        var task = TaskTestData.TaskIn(status);

        var result = task.EscalateForMissingContext(TaskTestData.Agent, TaskTestData.Now);

        Assert.Equal(TaskErrors.InvalidTransition, result.Error);
        Assert.Equal(status, task.Status);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void EscalateWhileBlockedKeepsTheBlock()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Doing);
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));

        var result = task.EscalateForMissingContext(TaskTestData.Agent, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Backlog, task.Status);
        Assert.NotNull(task.Blocked);
    }
}
