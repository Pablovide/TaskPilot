using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemLinkTests
{
    [Fact]
    public void AddLinkDefaultsToRelatesTo()
    {
        var task = TaskTestData.NewTask();
        var target = TaskItemId.New();

        var result = task.AddLink(target, TaskTestData.Human(), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        var link = Assert.Single(task.Links);
        Assert.Equal(target, link.TargetTaskId);
        Assert.Equal(LinkType.RelatesTo, link.LinkType);
        Assert.Equal(TaskTestData.Later, task.UpdatedAt);
    }

    [Theory]
    [InlineData(LinkType.Blocks)]
    [InlineData(LinkType.DependsOn)]
    public void AddLinkKeepsGivenType(LinkType type)
    {
        var task = TaskTestData.NewTask();

        var result = task.AddLink(TaskItemId.New(), TaskTestData.Human(), TaskTestData.Now, type);

        Assert.Equal(type, result.Value.LinkType);
    }

    [Fact]
    public void AddLinkToSelfFails()
    {
        var task = TaskTestData.NewTask();

        var result = task.AddLink(task.Id, TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.SelfLink, result.Error);
        Assert.Empty(task.Links);
    }

    [Fact]
    public void AddSameTargetAndTypeTwiceFails()
    {
        var task = TaskTestData.NewTask();
        var target = TaskItemId.New();
        TaskTestData.AssertSuccess(task.AddLink(target, TaskTestData.Human(), TaskTestData.Now, LinkType.Blocks));

        var result = task.AddLink(target, TaskTestData.Human(), TaskTestData.Now, LinkType.Blocks);

        Assert.Equal(TaskErrors.DuplicateLink, result.Error);
        Assert.Single(task.Links);
    }

    [Fact]
    public void SameTargetWithAnotherTypeIsNotADuplicate()
    {
        var task = TaskTestData.NewTask();
        var target = TaskItemId.New();
        TaskTestData.AssertSuccess(task.AddLink(target, TaskTestData.Human(), TaskTestData.Now, LinkType.Blocks));

        var result = task.AddLink(target, TaskTestData.Human(), TaskTestData.Now, LinkType.DependsOn);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, task.Links.Count);
    }

    [Fact]
    public void AddLinkWithUnknownTypeThrows()
    {
        var task = TaskTestData.NewTask();

        Assert.Throws<ArgumentOutOfRangeException>(() => task.AddLink(TaskItemId.New(), TaskTestData.Human(), TaskTestData.Now, (LinkType)99));
    }

    [Fact]
    public void RemoveLinkDeletesIt()
    {
        var task = TaskTestData.NewTask();
        var link = task.AddLink(TaskItemId.New(), TaskTestData.Human(), TaskTestData.Now).Value;

        var result = task.RemoveLink(link.Id, TaskTestData.Human(), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Empty(task.Links);
        Assert.Equal(TaskTestData.Later, task.UpdatedAt);
    }

    [Fact]
    public void RemoveUnknownLinkFails()
    {
        var task = TaskTestData.NewTask();

        var result = task.RemoveLink(TaskLinkId.New(), TaskTestData.Human(), TaskTestData.Now);

        Assert.Equal(TaskErrors.LinkNotFound, result.Error);
    }
}
