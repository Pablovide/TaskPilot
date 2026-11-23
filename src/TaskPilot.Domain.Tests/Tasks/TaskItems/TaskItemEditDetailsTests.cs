using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemEditDetailsTests
{
    [Fact]
    public void EditDetailsTrimsAndStoresTitleAndDescriptionAndRaisesOneEvent()
    {
        var task = TaskTestData.NewTask();

        var result = task.EditDetails("  New title  ", "  New body  ", TaskTestData.Human(), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal("New title", task.Title);
        Assert.Equal("New body", task.Description);
        Assert.Equal(TaskTestData.Later, task.UpdatedAt);
        var raised = Assert.IsType<TaskDetailsEdited>(Assert.Single(task.DomainEvents));
        Assert.True(raised.TitleChanged);
        Assert.True(raised.DescriptionChanged);
    }

    [Fact]
    public void NullDescriptionBecomesEmpty()
    {
        var task = TaskTestData.NewTask();

        var result = task.EditDetails("Title", null, TaskTestData.Human(), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, task.Description);
    }

    [Theory]
    [InlineData(TaskStatus.Backlog)]
    [InlineData(TaskStatus.ToDo)]
    [InlineData(TaskStatus.Doing)]
    [InlineData(TaskStatus.Review)]
    public void EditDetailsIsAllowedInEveryOpenStatus(TaskStatus status)
    {
        var task = TaskTestData.TaskIn(status);

        Assert.True(task.EditDetails("Title", "Body", TaskTestData.Human(), TaskTestData.Later).IsSuccess);
    }

    [Fact]
    public void EditDetailsInDoneFailsAndChangesNothing()
    {
        var task = TaskTestData.TaskIn(TaskStatus.Done);
        var title = task.Title;
        var updated = task.UpdatedAt;

        var result = task.EditDetails("Other", "Other", TaskTestData.Human(), TaskTestData.Later);

        Assert.Equal(TaskErrors.TaskClosed, result.Error);
        Assert.Equal(title, task.Title);
        Assert.Equal(updated, task.UpdatedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyTitleFailsAndChangesNothing(string? title)
    {
        var task = TaskTestData.NewTask();

        var result = task.EditDetails(title, "Other body", TaskTestData.Human(), TaskTestData.Later);

        Assert.Equal(TaskErrors.TitleRequired, result.Error);
        Assert.Equal("Fix login", task.Title);
        Assert.Equal("Details", task.Description);
        Assert.Equal(TaskTestData.Now, task.UpdatedAt);
    }

    [Fact]
    public void TitleLongerThanTheLimitFailsButTheLimitItselfPasses()
    {
        var task = TaskTestData.NewTask();

        Assert.Equal(TaskErrors.TitleTooLong, task.EditDetails(new string('a', TaskItem.TitleMaxLength + 1), "x", TaskTestData.Human(), TaskTestData.Later).Error);
        Assert.Equal("Fix login", task.Title);
        Assert.True(task.EditDetails(new string('a', TaskItem.TitleMaxLength), "x", TaskTestData.Human(), TaskTestData.Later).IsSuccess);
    }

    [Fact]
    public void TitleLengthIsMeasuredAfterTrimming()
    {
        var task = TaskTestData.NewTask();

        Assert.True(task.EditDetails($" {new string('a', TaskItem.TitleMaxLength)} ", null, TaskTestData.Human(), TaskTestData.Later).IsSuccess);
    }

    [Fact]
    public void DescriptionLongerThanTheLimitFailsAndChangesNothing()
    {
        var task = TaskTestData.NewTask();

        var result = task.EditDetails("New title", new string('b', TaskItem.DescriptionMaxLength + 1), TaskTestData.Human(), TaskTestData.Later);

        Assert.Equal(TaskErrors.DescriptionTooLong, result.Error);
        Assert.Equal("Fix login", task.Title);
        Assert.Equal("Details", task.Description);
        Assert.True(task.EditDetails("New title", new string('b', TaskItem.DescriptionMaxLength), TaskTestData.Human(), TaskTestData.Later).IsSuccess);
    }
}
