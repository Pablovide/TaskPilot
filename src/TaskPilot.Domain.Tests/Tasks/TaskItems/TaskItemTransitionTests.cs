using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemTransitionTests
{
    [Fact]
    public void StartDoingMovesToDoWithAssigneeToDoing()
    {
        var task = TaskTestData.TaskIn(TaskStatus.ToDo);
        var by = TaskTestData.Human();
        TaskTestData.AssertSuccess(task.Assign(by, by, TaskTestData.Now));
        task.ClearDomainEvents();

        var result = task.StartDoing(by, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Doing, task.Status);
        var changed = Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents));
        Assert.Equal((TaskStatus.ToDo, TaskStatus.Doing), (changed.From, changed.To));
        Assert.Equal(by, changed.ChangedBy);
    }

    [Fact]
    public void StartDoingWithoutAssigneeFails()
    {
        var task = TaskTestData.TaskIn(TaskStatus.ToDo);

        var result = task.StartDoing(TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.AssigneeRequired, result.Error);
        Assert.Equal(TaskStatus.ToDo, task.Status);
        Assert.Empty(task.DomainEvents);
    }

    [Theory]
    [InlineData(TaskStatus.Backlog)]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Review)]
    [InlineData(TaskStatus.Done)]
    public void StartDoingOutsideToDoFails(TaskStatus status)
    {
        var task = TaskTestData.TaskIn(status);

        var result = task.StartDoing(TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.InvalidTransition, result.Error);
        Assert.Equal(status, task.Status);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void StartDoingWhileBlockedFails()
    {
        var task = TaskTestData.TaskIn(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(task.Assign(TaskTestData.Human(), TaskTestData.Human(), TaskTestData.Now));
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));

        var result = task.StartDoing(TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.Blocked, result.Error);
        Assert.Equal(TaskStatus.ToDo, task.Status);
    }

    [Fact]
    public void SendToReviewMovesDoingToReview()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Doing);

        var result = task.SendToReview(TaskTestData.Human(), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Review, task.Status);
        var changed = Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents));
        Assert.Equal((TaskStatus.Doing, TaskStatus.Review), (changed.From, changed.To));
    }

    [Theory]
    [InlineData(TaskStatus.Backlog)]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Review)]
    [InlineData(TaskStatus.Done)]
    public void SendToReviewOutsideDoingFails(TaskStatus status)
    {
        var task = TaskTestData.TaskIn(status);

        var result = task.SendToReview(TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.InvalidTransition, result.Error);
        Assert.Equal(status, task.Status);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void SendToReviewWhileBlockedFails()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Doing);
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));

        var result = task.SendToReview(TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.Blocked, result.Error);
        Assert.Equal(TaskStatus.Doing, task.Status);
    }

    [Fact]
    public void ReturnToDoingMovesReviewBackForRework()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Review);

        var result = task.ReturnToDoing(TaskTestData.Human(), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Doing, task.Status);
        var changed = Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents));
        Assert.Equal((TaskStatus.Review, TaskStatus.Doing), (changed.From, changed.To));
    }

    [Theory]
    [InlineData(TaskStatus.Backlog)]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Done)]
    public void ReturnToDoingOutsideReviewFails(TaskStatus status)
    {
        var task = TaskTestData.TaskIn(status);

        var result = task.ReturnToDoing(TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.InvalidTransition, result.Error);
        Assert.Equal(status, task.Status);
    }

    [Fact]
    public void CompleteMovesReviewToDoneAndSetsResolvedAt()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Review);

        var result = task.Complete(TaskTestData.Human(), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Done, task.Status);
        Assert.Equal(TaskTestData.Later, task.ResolvedAt);
        var changed = Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents));
        Assert.Equal((TaskStatus.Review, TaskStatus.Done), (changed.From, changed.To));
    }

    [Theory]
    [InlineData(TaskStatus.Backlog)]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Done)]
    public void CompleteOutsideReviewFails(TaskStatus status)
    {
        var task = TaskTestData.TaskIn(status);
        var resolvedBefore = task.ResolvedAt;

        var result = task.Complete(TaskTestData.Human(), TaskTestData.Later);

        Assert.Equal(TaskErrors.InvalidTransition, result.Error);
        Assert.Equal(status, task.Status);
        Assert.Equal(resolvedBefore, task.ResolvedAt);
    }

    [Fact]
    public void CompleteWhileBlockedFailsAndLeavesResolvedAtEmpty()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Review);
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));

        var result = task.Complete(TaskTestData.Human(), TaskTestData.Later);

        Assert.Equal(TaskErrors.Blocked, result.Error);
        Assert.Equal(TaskStatus.Review, task.Status);
        Assert.Null(task.ResolvedAt);
    }

    [Theory]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Review)]
    public void ReturnToBacklogFromAnyOpenStatus(TaskStatus status)
    {
        var task = TaskTestData.TaskIn(status);

        var result = task.ReturnToBacklog(TaskTestData.Human(), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Backlog, task.Status);
        var changed = Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents));
        Assert.Equal((status, TaskStatus.Backlog), (changed.From, changed.To));
    }

    [Theory]
    [InlineData(TaskStatus.Backlog)]
    [InlineData(TaskStatus.Done)]
    public void ReturnToBacklogFromBacklogOrDoneFails(TaskStatus status)
    {
        var task = TaskTestData.TaskIn(status);

        var result = task.ReturnToBacklog(TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.InvalidTransition, result.Error);
        Assert.Equal(status, task.Status);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void BlockedTaskMayStillReturnToBacklog()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Doing);
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));

        var result = task.ReturnToBacklog(TaskTestData.Human(), TaskTestData.Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(TaskStatus.Backlog, task.Status);
        Assert.NotNull(task.Blocked);
    }

    [Fact]
    public void ScoreSurvivesReturnToBacklog()
    {
        var task = TaskTestData.TaskIn(TaskStatus.ToDo);
        var score = task.Score;

        TaskTestData.AssertSuccess(task.ReturnToBacklog(TaskTestData.Human(), TaskTestData.Now));

        Assert.Equal(score, task.Score);
    }

    [Fact]
    public void DoneIsTerminalForEveryMove()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Done);
        var by = TaskTestData.Human();

        Assert.Equal(TaskErrors.InvalidTransition, task.StartDoing(by, TaskTestData.Now).Error);
        Assert.Equal(TaskErrors.InvalidTransition, task.SendToReview(by, TaskTestData.Now).Error);
        Assert.Equal(TaskErrors.InvalidTransition, task.ReturnToDoing(by, TaskTestData.Now).Error);
        Assert.Equal(TaskErrors.InvalidTransition, task.Complete(by, TaskTestData.Now).Error);
        Assert.Equal(TaskErrors.InvalidTransition, task.ReturnToBacklog(by, TaskTestData.Now).Error);
        Assert.Equal(TaskErrors.InvalidTransition, task.EscalateForMissingContext(by, TaskTestData.Now).Error);
        Assert.Equal(TaskStatus.Done, task.Status);
    }

    [Fact]
    public void NullActorIsAProgrammingError()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Doing);

        Assert.Throws<ArgumentNullException>(() => task.SendToReview(null!, TaskTestData.Now));
    }
}
