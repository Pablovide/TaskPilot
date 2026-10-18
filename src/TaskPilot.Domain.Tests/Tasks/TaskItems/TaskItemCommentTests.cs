using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.TaskItems;

public class TaskItemCommentTests
{
    [Fact]
    public void AddCommentStoresCommentAndRaisesEvent()
    {
        var task = TaskTestData.NewTask();
        var author = TaskTestData.Human();

        var result = task.AddComment(author, "  Hello  ", null, TaskTestData.Later);

        Assert.True(result.IsSuccess);
        var comment = Assert.Single(task.Comments);
        Assert.Same(comment, result.Value);
        Assert.Equal(author, comment.Author);
        Assert.Equal("Hello", comment.Body);
        Assert.Equal(TaskTestData.Later, comment.CreatedAt);
        Assert.Null(comment.EditedAt);
        Assert.Null(comment.ReplyTo);
        var raised = Assert.IsType<CommentAdded>(Assert.Single(task.DomainEvents));
        Assert.Equal(comment.Id, raised.CommentId);
        Assert.Equal(author, raised.Author);
        Assert.Equal(task.Id, raised.TaskItemId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void AddCommentWithoutBodyFails(string? body)
    {
        var task = TaskTestData.NewTask();

        var result = task.AddComment(TaskTestData.Human(), body, null, TaskTestData.Now);

        Assert.Equal(TaskErrors.CommentBodyRequired, result.Error);
        Assert.Empty(task.Comments);
        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public void AddReplyReferencesExistingComment()
    {
        var task = TaskTestData.NewTask();
        var parent = task.AddComment(TaskTestData.Human(), "Question?", null, TaskTestData.Now).Value;

        var reply = task.AddComment(TaskTestData.Agent, "Answer", parent.Id, TaskTestData.Now);

        Assert.True(reply.IsSuccess);
        Assert.Equal(parent.Id, reply.Value.ReplyTo);
    }

    [Fact]
    public void AddReplyToUnknownCommentFails()
    {
        var task = TaskTestData.NewTask();

        var result = task.AddComment(TaskTestData.Human(), "Answer", CommentId.New(), TaskTestData.Now);

        Assert.Equal(TaskErrors.CommentNotFound, result.Error);
        Assert.Empty(task.Comments);
    }

    [Fact]
    public void AuthorCanEditHumanComment()
    {
        var task = TaskTestData.NewTask();
        var author = TaskTestData.Human();
        var comment = task.AddComment(author, "Old", null, TaskTestData.Now).Value;

        var result = task.EditComment(comment.Id, author, " New ", TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal("New", comment.Body);
        Assert.Equal(TaskTestData.Later, comment.EditedAt);
        Assert.Equal(TaskTestData.Now, comment.CreatedAt);
    }

    [Fact]
    public void OtherHumanCannotEditComment()
    {
        var task = TaskTestData.NewTask();
        var comment = task.AddComment(TaskTestData.Human(), "Old", null, TaskTestData.Now).Value;

        var result = task.EditComment(comment.Id, TaskTestData.Human(), "New", TaskTestData.Later);

        Assert.Equal(TaskErrors.NotCommentAuthor, result.Error);
        Assert.Equal("Old", comment.Body);
        Assert.Null(comment.EditedAt);
    }

    [Fact]
    public void AgentCannotEditHumanComment()
    {
        var task = TaskTestData.NewTask();
        var comment = task.AddComment(TaskTestData.Human(), "Old", null, TaskTestData.Now).Value;

        var result = task.EditComment(comment.Id, TaskTestData.Agent, "New", TaskTestData.Later);

        Assert.Equal(TaskErrors.NotCommentAuthor, result.Error);
        Assert.Equal("Old", comment.Body);
    }

    [Fact]
    public void AgentCommentIsImmutableEvenForTheAgent()
    {
        var task = TaskTestData.NewTask();
        var comment = task.AddComment(TaskTestData.Agent, "Old", null, TaskTestData.Now).Value;

        var byAgent = task.EditComment(comment.Id, TaskTestData.Agent, "New", TaskTestData.Later);
        var byHuman = task.EditComment(comment.Id, TaskTestData.Human(), "New", TaskTestData.Later);

        Assert.Equal(TaskErrors.AgentCommentImmutable, byAgent.Error);
        Assert.Equal(TaskErrors.AgentCommentImmutable, byHuman.Error);
        Assert.Equal("Old", comment.Body);
        Assert.Null(comment.EditedAt);
    }

    [Fact]
    public void EditUnknownCommentFails()
    {
        var task = TaskTestData.NewTask();

        var result = task.EditComment(CommentId.New(), TaskTestData.Human(), "New", TaskTestData.Now);

        Assert.Equal(TaskErrors.CommentNotFound, result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void EditWithEmptyBodyFails(string? body)
    {
        var task = TaskTestData.NewTask();
        var author = TaskTestData.Human();
        var comment = task.AddComment(author, "Old", null, TaskTestData.Now).Value;

        var result = task.EditComment(comment.Id, author, body, TaskTestData.Later);

        Assert.Equal(TaskErrors.CommentBodyRequired, result.Error);
        Assert.Equal("Old", comment.Body);
    }
}
