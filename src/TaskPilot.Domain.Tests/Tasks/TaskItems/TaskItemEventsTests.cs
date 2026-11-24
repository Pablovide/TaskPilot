using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

// Events added by task 3.4 (A3, C5): raised exactly once on success, never on a failure or a no-op.
public class TaskItemEventsTests
{
    private static readonly AttachmentId AnAttachmentId = AttachmentId.New();

    [Fact]
    public void EditDetailsRaisesOneEventWithTheFlagsOfTheChangedFieldsOnly()
    {
        var task = TaskTestData.NewTask();
        var by = TaskTestData.Human();

        TaskTestData.AssertSuccess(task.EditDetails("New title", task.Description, by, TaskTestData.Later));

        var raised = Assert.IsType<TaskDetailsEdited>(Assert.Single(task.DomainEvents));
        Assert.Equal(task.Id, raised.TaskItemId);
        Assert.True(raised.TitleChanged);
        Assert.False(raised.DescriptionChanged);
        Assert.Equal(by, raised.By);
        Assert.Equal(TaskTestData.Later, raised.OccurredAt);
    }

    [Fact]
    public void EditDetailsOfOnlyTheDescriptionFlagsOnlyTheDescription()
    {
        var task = TaskTestData.NewTask();

        TaskTestData.AssertSuccess(task.EditDetails(task.Title, "Other", TaskTestData.Human(), TaskTestData.Later));

        var raised = Assert.IsType<TaskDetailsEdited>(Assert.Single(task.DomainEvents));
        Assert.False(raised.TitleChanged);
        Assert.True(raised.DescriptionChanged);
    }

    [Fact]
    public void EditDetailsWithIdenticalTrimmedTextSucceedsRaisesNothingAndStillTouchesUpdatedAt()
    {
        var task = TaskTestData.NewTask();

        var result = task.EditDetails($"  {task.Title}  ", $" {task.Description} ", TaskTestData.Human(), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Empty(task.DomainEvents);
        Assert.Equal(TaskTestData.Later, task.UpdatedAt);
    }

    [Fact]
    public void EditDetailsFailureRaisesNothing()
    {
        var task = TaskTestData.NewTask();

        Assert.True(task.EditDetails(" ", "x", TaskTestData.Human(), TaskTestData.Later).IsFailure);

        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void EditDetailsWithoutActorThrows()
    {
        var task = TaskTestData.NewTask();

        Assert.Throws<ArgumentNullException>(() => task.EditDetails("t", "d", null!, TaskTestData.Later));
    }

    [Fact]
    public void EditCommentRaisesOneEventWhenTheTrimmedBodyChanges()
    {
        var task = TaskTestData.NewTask();
        var author = TaskTestData.Human();
        var comment = task.AddComment(author, "Old", null, TaskTestData.Now).Value;
        task.ClearDomainEvents();

        TaskTestData.AssertSuccess(task.EditComment(comment.Id, author, " New ", TaskTestData.Later));

        var raised = Assert.IsType<CommentEdited>(Assert.Single(task.DomainEvents));
        Assert.Equal(task.Id, raised.TaskItemId);
        Assert.Equal(comment.Id, raised.CommentId);
        Assert.Equal(author, raised.Editor);
        Assert.Equal(TaskTestData.Later, raised.OccurredAt);
        Assert.Equal(TaskTestData.Later, comment.EditedAt);
    }

    [Fact]
    public void EditCommentWithIdenticalTrimmedBodySucceedsRaisesNothingAndKeepsEditedAt()
    {
        var task = TaskTestData.NewTask();
        var author = TaskTestData.Human();
        var comment = task.AddComment(author, "Same", null, TaskTestData.Now).Value;
        task.ClearDomainEvents();

        var result = task.EditComment(comment.Id, author, "  Same ", TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Empty(task.DomainEvents);
        Assert.Null(comment.EditedAt);
        Assert.Equal(TaskTestData.Later, task.UpdatedAt);
    }

    [Fact]
    public void EditCommentFailureRaisesNothing()
    {
        var task = TaskTestData.NewTask();
        var comment = task.AddComment(TaskTestData.Human(), "Old", null, TaskTestData.Now).Value;
        task.ClearDomainEvents();

        Assert.True(task.EditComment(comment.Id, TaskTestData.Human(), "New", TaskTestData.Later).IsFailure);

        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void AddAttachmentRaisesOneEventAndKeepsTheGivenId()
    {
        var task = TaskTestData.NewTask();
        var uploader = UserId.New();

        var result = task.AddAttachment(AnAttachmentId, " spec.pdf ", "application/pdf", 500, 1000, "k", uploader, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(AnAttachmentId, result.Value.Id);
        var raised = Assert.IsType<AttachmentAdded>(Assert.Single(task.DomainEvents));
        Assert.Equal(task.Id, raised.TaskItemId);
        Assert.Equal(AnAttachmentId, raised.AttachmentId);
        Assert.Equal("spec.pdf", raised.FileName);
        Assert.Equal(500, raised.SizeBytes);
        Assert.Equal(Actor.Human(uploader), raised.By);
        Assert.Equal(TaskTestData.Later, raised.OccurredAt);
    }

    [Fact]
    public void AddAttachmentFailureRaisesNothing()
    {
        var task = TaskTestData.NewTask();

        Assert.True(task.AddAttachment(AnAttachmentId, "a", "text/plain", 2000, 1000, "k", UserId.New(), TaskTestData.Now).IsFailure);
        Assert.True(task.AddAttachment(AnAttachmentId, "", "text/plain", 5, 1000, "k", UserId.New(), TaskTestData.Now).IsFailure);

        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void AddLinkRaisesOneEventWithTheLinkAndTarget()
    {
        var task = TaskTestData.NewTask();
        var target = TaskItemId.New();
        var by = TaskTestData.Human();

        var link = task.AddLink(target, by, TaskTestData.Later, LinkType.Blocks).Value;

        var raised = Assert.IsType<TaskLinkAdded>(Assert.Single(task.DomainEvents));
        Assert.Equal(task.Id, raised.TaskItemId);
        Assert.Equal(link.Id, raised.LinkId);
        Assert.Equal(target, raised.TargetTaskId);
        Assert.Equal(LinkType.Blocks, raised.LinkType);
        Assert.Equal(by, raised.By);
        Assert.Equal(TaskTestData.Later, raised.OccurredAt);
    }

    [Fact]
    public void AddLinkSelfOrDuplicateRaisesNothingMore()
    {
        var task = TaskTestData.NewTask();
        var target = TaskItemId.New();
        var by = TaskTestData.Human();
        TaskTestData.AssertSuccess(task.AddLink(target, by, TaskTestData.Now));
        task.ClearDomainEvents();

        Assert.Equal(TaskErrors.SelfLink, task.AddLink(task.Id, by, TaskTestData.Later).Error);
        Assert.Equal(TaskErrors.DuplicateLink, task.AddLink(target, by, TaskTestData.Later).Error);

        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void RemoveLinkRaisesOneEventWithTheRemovedLink()
    {
        var task = TaskTestData.NewTask();
        var target = TaskItemId.New();
        var by = TaskTestData.Human();
        var link = task.AddLink(target, by, TaskTestData.Now, LinkType.DependsOn).Value;
        task.ClearDomainEvents();

        TaskTestData.AssertSuccess(task.RemoveLink(link.Id, by, TaskTestData.Later));

        var raised = Assert.IsType<TaskLinkRemoved>(Assert.Single(task.DomainEvents));
        Assert.Equal(task.Id, raised.TaskItemId);
        Assert.Equal(link.Id, raised.LinkId);
        Assert.Equal(target, raised.TargetTaskId);
        Assert.Equal(LinkType.DependsOn, raised.LinkType);
        Assert.Equal(by, raised.By);
    }

    [Fact]
    public void RemoveUnknownLinkRaisesNothing()
    {
        var task = TaskTestData.NewTask();

        Assert.Equal(TaskErrors.LinkNotFound, task.RemoveLink(TaskLinkId.New(), TaskTestData.Human(), TaskTestData.Later).Error);

        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void PromoteManuallyPutsTheScoreOnTheStatusChange()
    {
        var task = TaskTestData.NewTask();

        TaskTestData.AssertSuccess(task.PromoteManually(Score.Create(8).Value, TaskTestData.Human(), TaskTestData.Later));

        var raised = Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents));
        Assert.Equal(Score.Create(8).Value, raised.Score);
    }

    [Fact]
    public void PromoteToToDoPutsTheConfirmedScoreOnTheStatusChange()
    {
        var task = TaskTestData.NewTask();

        TaskTestData.AssertSuccess(task.PromoteToToDo(TaskTestData.Ready(task.Id, 3), TaskTestData.Human(), TaskTestData.Later));

        var raised = Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents));
        Assert.Equal(Score.Create(3).Value, raised.Score);
    }

    [Fact]
    public void OtherTransitionsLeaveTheScoreNull()
    {
        var task = TaskTestData.TaskIn(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(task.Assign(TaskTestData.Human(), TaskTestData.Human(), TaskTestData.Now));
        task.ClearDomainEvents();

        TaskTestData.AssertSuccess(task.StartDoing(TaskTestData.Human(), TaskTestData.Later));

        Assert.Null(Assert.IsType<TaskStatusChanged>(Assert.Single(task.DomainEvents)).Score);
    }

    [Fact]
    public void MoveWithinAColumnRaisesNothing()
    {
        var task = TaskTestData.NewTask();

        TaskTestData.AssertSuccess(task.Move(5m, TaskTestData.Later));

        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void AssignFailureRaisesNothing()
    {
        var task = TaskTestData.AssignedToHuman(out _);

        Assert.Equal(TaskErrors.AlreadyAssigned, task.Assign(TaskTestData.Human(), TaskTestData.Human(), TaskTestData.Later).Error);

        Assert.Empty(task.DomainEvents);
    }
}
