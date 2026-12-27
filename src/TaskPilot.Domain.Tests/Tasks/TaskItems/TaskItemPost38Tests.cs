using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

/// <summary>Post-3.8: backward moves (ADR 0135), attachment removal (ADR 0136), block author (ADR 0138).</summary>
public class TaskItemPost38Tests
{
    [Theory]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Review)]
    [InlineData(TaskStatus.Done)]
    public void ReturnToToDoFromDoingReviewDoneMovesToToDoKeepsScoreAndBlock(TaskStatus from)
    {
        var task = TaskTestData.TaskIn(from);
        if (from != TaskStatus.Done)
        {
            TaskTestData.AssertSuccess(task.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));
            task.ClearDomainEvents();
        }

        var (score, assignee, block, branch) = (task.Score, task.Assignee!, task.Blocked, task.WorkingBranch);
        var by = TaskTestData.Human();

        TaskTestData.AssertSuccess(task.ReturnToToDo(by, TaskTestData.Later));

        Assert.Equal(TaskStatus.ToDo, task.Status);
        Assert.Equal((score, block, branch), (task.Score, task.Blocked, task.WorkingBranch));
        Assert.Equal(
            [
                new TaskStatusChanged(task.Id, from, TaskStatus.ToDo, by, TaskTestData.Later),
                new TaskUnassigned(task.Id, assignee, by, UnassignReason.MovedToToDo, TaskTestData.Later),
            ],
            task.DomainEvents);
    }

    [Fact]
    public void ReturnToToDoFromDoneClearsResolvedAt()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Done);
        Assert.NotNull(task.ResolvedAt);

        TaskTestData.AssertSuccess(task.ReturnToToDo(TaskTestData.Human(), TaskTestData.Later));

        Assert.Null(task.ResolvedAt);
    }

    [Theory]
    [InlineData(TaskStatus.Backlog)]
    [InlineData(TaskStatus.ToDo)]
    public void ReturnToToDoFromBacklogOrToDoIsInvalidTransition(TaskStatus from)
    {
        var task = TaskTestData.TaskIn(from);

        Assert.Equal(TaskErrors.InvalidTransition, task.ReturnToToDo(TaskTestData.Human(), TaskTestData.Later).Error);
        Assert.Equal(from, task.Status);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void ReturnToToDoWhileBlockedIsAllowed()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Doing);
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));

        TaskTestData.AssertSuccess(task.ReturnToToDo(TaskTestData.Human(), TaskTestData.Later));

        Assert.NotNull(task.Blocked);
    }

    [Fact]
    public void ReturnToBacklogFromDoneReopensAndClearsResolvedAt()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Done);

        TaskTestData.AssertSuccess(task.ReturnToBacklog(TaskTestData.Human(), TaskTestData.Later));

        Assert.Equal(TaskStatus.Backlog, task.Status);
        Assert.Null(task.ResolvedAt);
        Assert.NotNull(task.Score);
    }

    [Fact]
    public void ReturnToBacklogWhileBlockedIsAllowed()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Review);
        TaskTestData.AssertSuccess(task.FlagBlocked("waiting", TaskTestData.Human(), TaskTestData.Now));

        TaskTestData.AssertSuccess(task.ReturnToBacklog(TaskTestData.Human(), TaskTestData.Later));

        Assert.NotNull(task.Blocked);
    }

    [Fact]
    public void PromoteManuallyWithoutScoreWhenTaskHasScoreKeepsScore()
    {
        var task = Reopened();
        var score = task.Score;

        TaskTestData.AssertSuccess(task.PromoteManually(null, TaskTestData.Human(), TaskTestData.Later));

        Assert.Equal(TaskStatus.ToDo, task.Status);
        Assert.Equal(score, task.Score);
        Assert.Equal(score, Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents)).Score);
    }

    [Fact]
    public void PromoteManuallyWithoutScoreWhenTaskHasNoScoreFailsScoreRequired()
    {
        var task = TaskTestData.NewTask();

        var result = task.PromoteManually(null, TaskTestData.Human(), TaskTestData.Later);

        Assert.Equal(TaskErrors.ScoreRequired, result.Error);
        Assert.Equal(TaskStatus.Backlog, task.Status);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void PromoteManuallyWithScoreReplacesScore()
    {
        var task = Reopened();

        TaskTestData.AssertSuccess(task.PromoteManually(Score.Create(13).Value, TaskTestData.Human(), TaskTestData.Later));

        Assert.Equal(13, task.Score!.Value.Value);
    }

    [Theory]
    [InlineData(TaskStatus.Backlog)]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Done)]
    public void CompleteStillOnlyFromReview(TaskStatus from)
    {
        var task = TaskTestData.TaskIn(from);

        Assert.Equal(TaskErrors.InvalidTransition, task.Complete(TaskTestData.Human(), TaskTestData.Later).Error);
    }

    [Fact]
    public void AssignOnDoneStillTaskClosed()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Done);

        Assert.Equal(TaskErrors.TaskClosed, task.Assign(TaskTestData.Human(), TaskTestData.Human(), TaskTestData.Later).Error);
    }

    [Fact]
    public void RemoveAttachmentExistingRemovesAndRaisesAttachmentRemoved()
    {
        var task = TaskTestData.NewTask();
        var added = Attach(task);
        var by = TaskTestData.Human();

        var result = task.RemoveAttachment(added.Id, by, TaskTestData.Later);

        Assert.Same(added, result.Value);
        Assert.Empty(task.Attachments);
        Assert.Equal(TaskTestData.Later, task.UpdatedAt);
        Assert.Equal(
            new AttachmentRemoved(task.Id, added.Id, "spec.pdf", by, TaskTestData.Later),
            Assert.Single(task.DomainEvents));
    }

    [Fact]
    public void RemoveAttachmentUnknownFailsAttachmentNotFound()
    {
        var task = TaskTestData.NewTask();
        Attach(task);

        var result = task.RemoveAttachment(AttachmentId.New(), TaskTestData.Human(), TaskTestData.Later);

        Assert.Equal(TaskErrors.AttachmentNotFound, result.Error);
        Assert.Single(task.Attachments);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void RemoveAttachmentOnDoneTaskIsAllowed()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Done);
        var added = Attach(task);

        Assert.True(task.RemoveAttachment(added.Id, TaskTestData.Human(), TaskTestData.Later).IsSuccess);
    }

    [Fact]
    public void FlagBlockedByAgentSetsSetByAgent()
    {
        var task = TaskTestData.NewTask();

        TaskTestData.AssertSuccess(task.FlagBlocked("stuck", TaskTestData.Agent, TaskTestData.Now));

        Assert.True(task.Blocked!.SetByAgent);
    }

    [Fact]
    public void FlagBlockedByHumanSetByAgentFalse()
    {
        var task = TaskTestData.NewTask();

        TaskTestData.AssertSuccess(task.FlagBlocked("stuck", TaskTestData.Human(), TaskTestData.Now));

        Assert.False(task.Blocked!.SetByAgent);
    }

    [Fact]
    public void TaskErrorsAgentNotAssignedIsConflict()
    {
        Assert.Equal("Tasks.AgentNotAssigned", TaskErrors.AgentNotAssigned.Code);
        Assert.Equal(TaskPilot.Domain.Common.Results.ErrorType.Conflict, TaskErrors.AgentNotAssigned.Type);
    }

    [Fact]
    public void TaskErrorsContextNoteRequiredRemoved() =>
        Assert.Null(typeof(TaskErrors).GetField("ContextNoteRequired"));

    [Fact]
    public void ActivityTypeAppendedValuesAttachmentRemoved19AgentRunRetried20()
    {
        Assert.Equal(19, (int)TaskPilot.Domain.Tasks.Activity.ActivityType.AttachmentRemoved);
        Assert.Equal(20, (int)TaskPilot.Domain.Tasks.Activity.ActivityType.AgentRunRetried);
    }

    private static TaskItem Reopened()
    {
        var task = TaskTestData.TaskIn(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(task.ReturnToBacklog(TaskTestData.Human(), TaskTestData.Now));
        task.ClearDomainEvents();

        return task;
    }

    private static Attachment Attach(TaskItem task)
    {
        var added = task.AddAttachment(
            AttachmentId.New(), "spec.pdf", "application/pdf", 10, 100, "key", UserId.New(), TaskTestData.Now);
        task.ClearDomainEvents();

        return added.Value;
    }
}
