using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.Commands;

public class CommentCommandsTests
{
    private readonly FakeTaskItemRepository _tasks = new();
    private readonly FakeProjectRepository _projects = new();
    private readonly FakeProjectAccessService _access = new();
    private readonly FakeOptimisticUnitOfWork _unitOfWork = new();
    private readonly FakeTaskReadStore _readStore = new();
    private readonly Project _project = Project.Create(
        ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, keyTaken: false, TaskTestData.Now).Value;
    private readonly CommandUser _user = new(UserId.New(), IsAdmin: false);
    private readonly TaskItem _task;
    private readonly CommentCommands _commands;

    public CommentCommandsTests()
    {
        _projects.Items.Add(_project);
        _task = TaskItem.Create(
            _project.Id, TaskNumber.Create(1).Value, "Fix login", "Details", TaskTestData.Human(), 1m, TaskTestData.Now).Value;
        _tasks.Items.Add(_task);
        _commands = new CommentCommands(new TaskWriteGuard(new ProjectAccessGuard(_projects, _tasks, _access), _unitOfWork), _readStore);

        // The fake read store is not backed by the aggregate: mirror the comments just before every save so the re-read finds them.
        _unitOfWork.BeforeSave = SyncReadStore;
    }

    private void SyncReadStore()
    {
        _readStore.Comments.Clear();
        foreach (var c in _task.Comments)
        {
            _readStore.Comments.Add(new CommentReadModel(c.Id.Value, _task.Id.Value, c.Author.Kind, c.Author.UserId?.Value, "Author",
                c.Body, c.CreatedAt, c.EditedAt, c.ReplyTo?.Value));
        }
    }

    private AddCommentInput Add(string? body = "Hello", Guid? replyTo = null, Guid? taskId = null) =>
        new(taskId ?? _task.Id.Value, body, replyTo);

    private EditCommentInput Edit(Guid commentId, string? body = "Edited", long version = 1, Guid? taskId = null) =>
        new(taskId ?? _task.Id.Value, commentId, body, version);

    private Guid SeedComment(Actor author)
    {
        var comment = _task.AddComment(author, "Original", null, TaskTestData.Now).Value;
        SyncReadStore();
        return comment.Id.Value;
    }

    private Guid SeedOwnComment() => SeedComment(_user.Actor);

    [Fact]
    public async Task AddSucceedsAndReturnsTheReReadComment()
    {
        var result = await _commands.AddAsync(_user, Add("  Hello  "), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal("Hello", result.Value.Body);
        Assert.Equal(_user.UserId.Value, result.Value.AuthorId);
        Assert.Single(_task.Comments);
        Assert.Equal(TaskTestData.Later, _task.UpdatedAt);
        Assert.Equal(1, _unitOfWork.SuccessfulSaves);
        Assert.Equal(1, _unitOfWork.LastExpectedVersion);
        Assert.Contains(nameof(ITaskReadStore.GetCommentAsync), _readStore.Calls);
    }

    [Fact]
    public async Task AddReplySucceeds()
    {
        var parent = SeedOwnComment();

        var result = await _commands.AddAsync(_user, Add("Reply", parent), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(parent, result.Value.ReplyTo);
    }

    [Fact]
    public async Task AddReplyToUnknownCommentIsNotFound()
    {
        var result = await _commands.AddAsync(_user, Add("Reply", Guid.NewGuid()), TaskTestData.Later);

        Assert.Equal(TaskErrors.CommentNotFound, result.Error);
        Assert.Equal(0, _unitOfWork.SuccessfulSaves);
    }

    [Fact]
    public async Task AddToUnknownTaskIsNotFound()
    {
        var result = await _commands.AddAsync(_user, Add(taskId: Guid.NewGuid()), TaskTestData.Later);

        Assert.Equal(TaskErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task AddWithoutAccessIsNotFound()
    {
        _access.DeniedProjects.Add(_project.Id);

        var result = await _commands.AddAsync(_user, Add(), TaskTestData.Later);

        Assert.Equal(TaskErrors.NotFound, result.Error);
        Assert.Empty(_task.Comments);
    }

    [Fact]
    public async Task AddInArchivedProjectIsRefused()
    {
        _project.Archive();

        var result = await _commands.AddAsync(_user, Add(), TaskTestData.Later);

        Assert.Equal(ProjectErrors.Archived, result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AddWithEmptyBodyIsRefused(string? body)
    {
        var result = await _commands.AddAsync(_user, Add(body), TaskTestData.Later);

        Assert.Equal(TaskErrors.CommentBodyRequired, result.Error);
    }

    [Fact]
    public async Task AddWithTooLongBodyIsRefusedAndTheLimitPasses()
    {
        var tooLong = await _commands.AddAsync(_user, Add(new string('a', TaskItem.CommentBodyMaxLength + 1)), TaskTestData.Later);
        var atLimit = await _commands.AddAsync(_user, Add(new string('a', TaskItem.CommentBodyMaxLength)), TaskTestData.Later);

        Assert.Equal(CommentCommands.BodyTooLong, tooLong.Error);
        Assert.True(atLimit.IsSuccess);
    }

    [Fact]
    public async Task AddRetriesAfterAConcurrentWriterThenSucceeds()
    {
        _unitOfWork.FailNextSaves = 2;

        var result = await _commands.AddAsync(_user, Add(), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, _unitOfWork.SaveAttempts);
        Assert.Equal(2, _unitOfWork.Discards);
    }

    [Fact]
    public async Task AddGivesUpAfterThreeConflictsWith409()
    {
        _unitOfWork.FailNextSaves = 3;

        var result = await _commands.AddAsync(_user, Add(), TaskTestData.Later);

        Assert.Equal(ConcurrencyErrors.Conflict, result.Error);
        Assert.Equal(3, _unitOfWork.SaveAttempts);
    }

    [Fact]
    public async Task EditSucceedsWithTheExpectedVersion()
    {
        var id = SeedOwnComment();

        var result = await _commands.EditAsync(_user, Edit(id, "  New text "), TaskTestData.Later);

        Assert.True(result.IsSuccess);
        Assert.Equal("New text", result.Value.Body);
        Assert.Equal(TaskTestData.Later, result.Value.EditedAt);
        Assert.Equal(1, _unitOfWork.LastExpectedVersion);
    }

    [Fact]
    public async Task EditWithStaleVersionFailsBeforeAnyRule()
    {
        var id = SeedComment(TaskTestData.Human());

        var result = await _commands.EditAsync(_user, Edit(id, version: 5), TaskTestData.Later);

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, result.Error);
        Assert.Equal(0, _unitOfWork.SaveAttempts);
    }

    [Fact]
    public async Task EditLosingTheRaceOnSaveIsPreconditionFailed()
    {
        var id = SeedOwnComment();
        _unitOfWork.FailNextSaves = 1;

        var result = await _commands.EditAsync(_user, Edit(id), TaskTestData.Later);

        Assert.Equal(ConcurrencyErrors.PreconditionFailed, result.Error);
        Assert.Equal(1, _unitOfWork.SaveAttempts);
        Assert.Equal(0, _unitOfWork.Discards);
    }

    [Fact]
    public async Task EditByAnotherUserIsForbidden()
    {
        var id = SeedComment(TaskTestData.Human());

        var result = await _commands.EditAsync(_user, Edit(id), TaskTestData.Later);

        Assert.Equal(TaskErrors.NotCommentAuthor, result.Error);
        Assert.Equal(0, _unitOfWork.SaveAttempts);
    }

    [Fact]
    public async Task EditOfAnAgentCommentIsForbidden()
    {
        var id = SeedComment(TaskTestData.Agent);

        var result = await _commands.EditAsync(_user, Edit(id), TaskTestData.Later);

        Assert.Equal(TaskErrors.AgentCommentImmutable, result.Error);
    }

    [Fact]
    public async Task EditOfUnknownCommentIsNotFound()
    {
        var result = await _commands.EditAsync(_user, Edit(Guid.NewGuid()), TaskTestData.Later);

        Assert.Equal(TaskErrors.CommentNotFound, result.Error);
    }

    [Fact]
    public async Task EditOnUnknownTaskIsNotFound()
    {
        var result = await _commands.EditAsync(_user, Edit(Guid.NewGuid(), taskId: Guid.NewGuid()), TaskTestData.Later);

        Assert.Equal(TaskErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task EditWithoutAccessIsNotFound()
    {
        var id = SeedOwnComment();
        _access.DeniedProjects.Add(_project.Id);

        var result = await _commands.EditAsync(_user, Edit(id), TaskTestData.Later);

        Assert.Equal(TaskErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task EditInArchivedProjectIsRefused()
    {
        var id = SeedOwnComment();
        _project.Archive();

        var result = await _commands.EditAsync(_user, Edit(id), TaskTestData.Later);

        Assert.Equal(ProjectErrors.Archived, result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task EditWithEmptyBodyIsRefused(string? body)
    {
        var id = SeedOwnComment();

        var result = await _commands.EditAsync(_user, Edit(id, body), TaskTestData.Later);

        Assert.Equal(TaskErrors.CommentBodyRequired, result.Error);
    }

    [Fact]
    public async Task EditWithTooLongBodyIsRefused()
    {
        var id = SeedOwnComment();

        var result = await _commands.EditAsync(_user, Edit(id, new string('a', TaskItem.CommentBodyMaxLength + 1)), TaskTestData.Later);

        Assert.Equal(CommentCommands.BodyTooLong, result.Error);
    }
}
