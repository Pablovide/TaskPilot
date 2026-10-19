using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemBlockingTests
{
    [Fact]
    public void FlagBlockedStoresReasonKeepsAssigneeAndRaisesEvent()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Doing);
        var assignee = task.Assignee;
        var by = TaskTestData.Agent;

        var result = task.FlagBlocked("  Needs API key  ", by, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal("Needs API key", task.Blocked!.Text);
        Assert.Equal(TaskTestData.Later, task.Blocked.At);
        Assert.Equal(assignee, task.Assignee);
        Assert.Equal(TaskStatus.Doing, task.Status);
        var raised = Assert.IsType<TaskBlocked>(Assert.Single(task.DomainEvents));
        Assert.Equal("Needs API key", raised.Reason);
        Assert.Equal(by, raised.BlockedBy);
        Assert.Equal(TaskTestData.Later, raised.OccurredAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void FlagBlockedWithoutReasonFails(string? reason)
    {
        var task = TaskTestData.NewTask();

        var result = task.FlagBlocked(reason, TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.BlockReasonRequired, result.Error);
        Assert.Null(task.Blocked);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void FlagBlockedTwiceFails()
    {
        var task = TaskTestData.NewTask();
        TaskTestData.AssertSuccess(task.FlagBlocked("first", TaskTestData.Human(), TaskTestData.Now));
        task.ClearDomainEvents();

        var result = task.FlagBlocked("second", TaskTestData.Human(), TaskTestData.Later);

        Assert.Equal(TaskErrors.AlreadyBlocked, result.Error);
        Assert.Equal("first", task.Blocked!.Text);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void FlagBlockedInDoneFails()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Done);

        var result = task.FlagBlocked("late", TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.TaskClosed, result.Error);
        Assert.Null(task.Blocked);
    }

    [Fact]
    public void ClearBlockRemovesBlockAndRaisesEvent()
    {
        var task = TaskTestData.NewTask();
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));
        task.ClearDomainEvents();
        var by = TaskTestData.Human();

        var result = task.ClearBlock(by, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Null(task.Blocked);
        Assert.Equal(TaskTestData.Later, task.UpdatedAt);
        var raised = Assert.IsType<TaskUnblocked>(Assert.Single(task.DomainEvents));
        Assert.Equal(by, raised.UnblockedBy);
    }

    [Fact]
    public void ClearBlockWhenNotBlockedFails()
    {
        var task = TaskTestData.NewTask();

        var result = task.ClearBlock(TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.NotBlocked, result.Error);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void ClearedBlockAllowsMovingForwardAgain()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Doing);
        var by = TaskTestData.Human();
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", by, TaskTestData.Now));
        Assert.Equal(TaskErrors.Blocked, task.SendToReview(by, TaskTestData.Now).Error);

        TaskTestData.AssertSuccess(task.ClearBlock(by, TaskTestData.Now));
        var result = task.SendToReview(by, TaskTestData.Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Review, task.Status);
    }

    [Fact]
    public void ReturnToDoingIsAllowedWhileBlocked()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Review);
        var by = TaskTestData.Human();
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", by, TaskTestData.Now));

        var result = task.ReturnToDoing(by, TaskTestData.Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Doing, task.Status);
    }
}
