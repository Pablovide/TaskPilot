using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemAssignTests
{
    [Fact]
    public void AssignSetsAssigneeWithoutReassignmentOrEvent()
    {
        var task = TaskTestData.NewTask();
        var assignee = TaskTestData.Human();

        var result = task.Assign(assignee, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(assignee, task.Assignee);
        Assert.Equal(TaskTestData.Later, task.UpdatedAt);
        Assert.Empty(task.Reassignments);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void AssignToAgentIsAllowed()
    {
        var task = TaskTestData.NewTask();

        TaskTestData.AssertSuccess(task.Assign(TaskTestData.Agent, TaskTestData.Now));

        Assert.True(task.Assignee!.IsAgent);
    }

    [Fact]
    public void AssignWhenAlreadyAssignedFails()
    {
        var task = TaskTestData.AssignedToHuman(out var first);

        var result = task.Assign(TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.AlreadyAssigned, result.Error);
        Assert.Equal(first, task.Assignee);
    }

    [Fact]
    public void AssignInDoneFails()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Done);
        var assignee = task.Assignee;

        var result = task.Assign(TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.TaskClosed, result.Error);
        Assert.Equal(assignee, task.Assignee);
    }

    [Fact]
    public void AssignNullActorThrows()
    {
        var task = TaskTestData.NewTask();

        Assert.Throws<ArgumentNullException>(() => task.Assign(null!, TaskTestData.Now));
    }
}
