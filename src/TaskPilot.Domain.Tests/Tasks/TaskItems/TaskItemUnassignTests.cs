using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

/// <summary>ADR 0158: a move into Backlog or ToDo unassigns the task; the missing-context escalation is the exception.</summary>
public class TaskItemUnassignTests
{
    private const string ReturnToBacklog = nameof(TaskItem.ReturnToBacklog);
    private const string ReturnToToDo = nameof(TaskItem.ReturnToToDo);
    private const string PromoteManually = nameof(TaskItem.PromoteManually);
    private const string PromoteToToDo = nameof(TaskItem.PromoteToToDo);

    [Theory]
    [InlineData(ReturnToBacklog, TaskStatus.ToDo)]
    [InlineData(ReturnToBacklog, TaskStatus.Doing)]
    [InlineData(ReturnToBacklog, TaskStatus.Review)]
    [InlineData(ReturnToBacklog, TaskStatus.Done)]
    [InlineData(ReturnToToDo, TaskStatus.Doing)]
    [InlineData(ReturnToToDo, TaskStatus.Review)]
    [InlineData(ReturnToToDo, TaskStatus.Done)]
    [InlineData(PromoteManually, TaskStatus.Backlog)]
    [InlineData(PromoteToToDo, TaskStatus.Backlog)]
    public void EveryTransitionIntoBacklogOrToDoClearsTheAssignee(string command, TaskStatus from)
    {
        var assignee = TaskTestData.Human();
        var by = TaskTestData.Human();
        var task = Assigned(from, assignee);

        TaskTestData.AssertSuccess(Run(task, command, by));

        var to = command == ReturnToBacklog ? TaskStatus.Backlog : TaskStatus.ToDo;
        var reason = command == ReturnToBacklog ? UnassignReason.MovedToBacklog : UnassignReason.MovedToToDo;
        Assert.Equal(to, task.Status);
        Assert.Null(task.Assignee);
        Assert.Equal(
            new TaskUnassigned(task.Id, assignee, by, reason, TaskTestData.Later),
            Assert.Single(task.DomainEvents.OfType<TaskUnassigned>()));
    }

    [Fact]
    public void UnassigningRaisesTaskUnassignedOnceAfterTheStatusChange()
    {
        var assignee = TaskTestData.Agent;
        var by = TaskTestData.Human();
        var task = Assigned(TaskStatus.Review, assignee);

        TaskTestData.AssertSuccess(task.ReturnToToDo(by, TaskTestData.Later));

        Assert.Equal(
            [
                new TaskStatusChanged(task.Id, TaskStatus.Review, TaskStatus.ToDo, by, TaskTestData.Later),
                new TaskUnassigned(task.Id, assignee, by, UnassignReason.MovedToToDo, TaskTestData.Later),
            ],
            task.DomainEvents);
    }

    [Fact]
    public void UnassignedTaskMovedBackRaisesNoTaskUnassigned()
    {
        var task = TaskTestData.TaskIn(TaskStatus.ToDo);
        Assert.Null(task.Assignee);

        TaskTestData.AssertSuccess(task.ReturnToBacklog(TaskTestData.Human(), TaskTestData.Later));

        Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents));
    }

    [Fact]
    public void BlockedTaskMovedBackIsUnassignedAndStaysBlocked()
    {
        var task = Assigned(TaskStatus.Doing, TaskTestData.Human());
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));
        var block = task.Blocked;

        TaskTestData.AssertSuccess(task.ReturnToToDo(TaskTestData.Human(), TaskTestData.Later));

        Assert.Null(task.Assignee);
        Assert.NotNull(block);
        Assert.Equal(block, task.Blocked);
    }

    [Fact]
    public void MovingBackKeepsWorkingBranchScoreAndHandoverHistory()
    {
        var task = Assigned(TaskStatus.Doing, TaskTestData.Human());
        var branch = TaskTestData.Branch();
        TaskTestData.AssertSuccess(
            task.Reassign(TaskTestData.Agent, TaskTestData.Human(), "note", "Do it.", branch, TaskTestData.Now));
        var (score, handover) = (task.Score, Assert.Single(task.Reassignments));

        TaskTestData.AssertSuccess(task.ReturnToBacklog(TaskTestData.Human(), TaskTestData.Later));

        Assert.Null(task.Assignee);
        Assert.NotNull(score);
        Assert.Equal((score, branch), (task.Score, task.WorkingBranch));
        Assert.Same(handover, Assert.Single(task.Reassignments));
    }

    [Theory]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Review)]
    public void EscalateForMissingContextKeepsTheAssignee(TaskStatus from)
    {
        var task = Assigned(from, TaskTestData.Agent);

        TaskTestData.AssertSuccess(task.EscalateForMissingContext(TaskTestData.Agent, TaskTestData.Later));

        Assert.Equal(TaskStatus.Backlog, task.Status);
        Assert.Equal(TaskTestData.Agent, task.Assignee);
        Assert.Empty(task.DomainEvents.OfType<TaskUnassigned>());
    }

    [Theory]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Review)]
    public void MissingContextEscalationRaisesNoTaskUnassigned(TaskStatus from)
    {
        var task = Assigned(from, TaskTestData.Agent);

        Assert.True(task.EscalateForMissingContext(Actor.Agent(), TaskTestData.Later).IsSuccess);

        Assert.NotNull(task.Assignee);
        Assert.Empty(task.DomainEvents.OfType<TaskUnassigned>());
    }

    [Fact]
    public void ForwardMovesAndReturnToDoingKeepTheAssignee()
    {
        var assignee = TaskTestData.Human();
        var by = TaskTestData.Human();
        var task = Assigned(TaskStatus.ToDo, assignee);

        TaskTestData.AssertSuccess(task.StartDoing(by, TaskTestData.Later));
        Assert.Equal(assignee, task.Assignee);
        TaskTestData.AssertSuccess(task.SendToReview(by, TaskTestData.Later));
        Assert.Equal(assignee, task.Assignee);
        TaskTestData.AssertSuccess(task.ReturnToDoing(by, TaskTestData.Later));
        Assert.Equal(assignee, task.Assignee);

        Assert.Empty(task.DomainEvents.OfType<TaskUnassigned>());
    }

    [Fact]
    public void CompleteKeepsTheAssignee()
    {
        var assignee = TaskTestData.Human();
        var task = Assigned(TaskStatus.Review, assignee);

        TaskTestData.AssertSuccess(task.Complete(TaskTestData.Human(), TaskTestData.Later));

        Assert.Equal(assignee, task.Assignee);
        Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents));
    }

    [Fact]
    public void StartDoingAfterReturnToToDoNeedsAnAssignee()
    {
        var by = TaskTestData.Human();
        var task = Assigned(TaskStatus.Doing, by);
        TaskTestData.AssertSuccess(task.ReturnToToDo(by, TaskTestData.Later));

        Assert.Equal(TaskErrors.AssigneeRequired, task.StartDoing(by, TaskTestData.Later).Error);

        TaskTestData.AssertSuccess(task.Assign(by, by, TaskTestData.Later));
        TaskTestData.AssertSuccess(task.StartDoing(by, TaskTestData.Later));
    }

    [Theory]
    [InlineData(ReturnToBacklog, TaskStatus.Backlog)]
    [InlineData(ReturnToToDo, TaskStatus.ToDo)]
    [InlineData(PromoteManually, TaskStatus.Doing)]
    [InlineData(PromoteToToDo, TaskStatus.Doing)]
    public void FailedMoveKeepsTheAssignee(string command, TaskStatus from)
    {
        var assignee = TaskTestData.Human();
        var task = Assigned(from, assignee);

        Assert.Equal(TaskErrors.InvalidTransition, Run(task, command, TaskTestData.Human()).Error);

        Assert.Equal(assignee, task.Assignee);
        Assert.Empty(task.DomainEvents);
    }

    private static Result Run(TaskItem task, string command, Actor by) => command switch
    {
        ReturnToBacklog => task.ReturnToBacklog(by, TaskTestData.Later),
        ReturnToToDo => task.ReturnToToDo(by, TaskTestData.Later),
        PromoteManually => task.PromoteManually(Score.Create(3).Value, by, TaskTestData.Later),
        PromoteToToDo => task.PromoteToToDo(TaskTestData.Ready(task.Id), by, TaskTestData.Later),
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Unknown command."),
    };

    private static TaskItem Assigned(TaskStatus status, Actor assignee)
    {
        var task = TaskTestData.TaskIn(status, assignee);
        if (task.Assignee is null)
        {
            TaskTestData.AssertSuccess(task.Assign(assignee, assignee, TaskTestData.Now));
            task.ClearDomainEvents();
        }

        return task;
    }
}
