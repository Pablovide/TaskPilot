using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemCreateTests
{
    [Fact]
    public void CreateStartsInBacklogWithGivenFields()
    {
        var reporter = TaskTestData.Human();
        var projectId = ProjectId.New();
        var number = TaskNumber.Create(42).Value;

        var result = TaskItem.Create(projectId, number, "  Fix login  ", "  Details ", reporter, 2.5m, TaskTestData.Now);

        Assert.True(result.IsSuccess);
        var task = result.Value;
        Assert.Equal(TaskStatus.Backlog, task.Status);
        Assert.Equal(projectId, task.ProjectId);
        Assert.Equal(number, task.Number);
        Assert.Equal("Fix login", task.Title);
        Assert.Equal("Details", task.Description);
        Assert.Equal(reporter, task.Reporter);
        Assert.Equal(2.5m, task.Position);
        Assert.Equal(TaskTestData.Now, task.ReportedAt);
        Assert.Equal(TaskTestData.Now, task.UpdatedAt);
        Assert.Null(task.Assignee);
        Assert.Null(task.ResolvedAt);
        Assert.Null(task.Score);
        Assert.Null(task.WorkingBranch);
        Assert.Null(task.Blocked);
        Assert.Empty(task.Comments);
        Assert.Empty(task.Attachments);
        Assert.Empty(task.Links);
        Assert.Empty(task.Reassignments);
        Assert.Empty(task.Checkpoints);
        Assert.Empty(task.Summaries);
    }

    [Fact]
    public void CreateRaisesTaskCreated()
    {
        var reporter = TaskTestData.Agent;

        var task = TaskItem.Create(
            ProjectId.New(), TaskNumber.Create(1).Value, "Title", null, reporter, 1m, TaskTestData.Now).Value;

        var created = Assert.IsType<TaskCreated>(Assert.Single(task.DomainEvents));
        Assert.Equal(task.Id, created.TaskItemId);
        Assert.Equal(task.ProjectId, created.ProjectId);
        Assert.Equal(task.Number, created.Number);
        Assert.Equal(reporter, created.Reporter);
        Assert.Equal(TaskTestData.Now, created.OccurredAt);
    }

    [Fact]
    public void CreateWithNullDescriptionUsesEmptyDescription()
    {
        var task = TaskItem.Create(
            ProjectId.New(), TaskNumber.Create(1).Value, "Title", null, TaskTestData.Human(), 1m, TaskTestData.Now).Value;

        Assert.Equal(string.Empty, task.Description);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateWithoutTitleFails(string? title)
    {
        var result = TaskItem.Create(
            ProjectId.New(), TaskNumber.Create(1).Value, title, "d", TaskTestData.Human(), 1m, TaskTestData.Now);

        Assert.True(result.IsFailure);
        Assert.Equal(TaskErrors.TitleRequired, result.Error);
    }

    [Fact]
    public void CreateWithNullReporterThrows()
    {
        Assert.Throws<ArgumentNullException>(() => TaskItem.Create(
            ProjectId.New(), TaskNumber.Create(1).Value, "Title", "d", null!, 1m, TaskTestData.Now));
    }

    [Fact]
    public void MoveChangesPositionAndUpdatedAt()
    {
        var task = TaskTestData.NewTask();

        var result = task.Move(7.25m, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(7.25m, task.Position);
        Assert.Equal(TaskTestData.Later, task.UpdatedAt);
        Assert.Equal(TaskStatus.Backlog, task.Status);
    }

    [Fact]
    public void MoveFailsWhenTaskIsDone()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Done);
        var position = task.Position;
        var updatedAt = task.UpdatedAt;

        var result = task.Move(7.25m, TaskTestData.Later);

        Assert.Equal(TaskErrors.TaskClosed, result.Error);
        Assert.Equal(position, task.Position);
        Assert.Equal(updatedAt, task.UpdatedAt);
    }

    [Fact]
    public void TasksAreEqualById()
    {
        var task = TaskTestData.NewTask();
        var other = TaskTestData.NewTask();

        Assert.NotEqual(task, other);
        Assert.Equal(task, task);
    }
}
