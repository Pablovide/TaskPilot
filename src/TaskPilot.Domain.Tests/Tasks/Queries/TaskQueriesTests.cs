using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.Queries;

public sealed class TaskQueriesTests
{
    private static readonly Guid TaskId = Guid.NewGuid();
    private static readonly Guid Admin = Guid.NewGuid();
    private static readonly Guid Member = Guid.NewGuid();
    private static readonly Guid Outsider = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2026, 10, 22, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("admin", true)]
    [InlineData("member", true)]
    [InlineData("outsider", false)]
    public async Task GetAsyncFollowsTheProjectVisibilityMatrix(string who, bool visible)
    {
        var queries = new TaskQueries(new FakeStore());
        var (userId, isAdmin) = Caller(who);

        var result = await queries.GetAsync(TaskId, userId, isAdmin);

        Assert.Equal(visible, result.IsSuccess);
        if (!visible) Assert.Equal("Tasks.NotFound", result.Error.Code);
    }

    [Fact]
    public async Task GetAsyncMapsAMissingTaskToNotFound()
    {
        var result = await new TaskQueries(new FakeStore()).GetAsync(Guid.NewGuid(), Admin, true);

        Assert.True(result.IsFailure);
        Assert.Equal("Tasks.NotFound", result.Error.Code);
    }

    [Fact]
    public async Task GetAsyncReturnsTheAgentDisplayNameForAnAgentAssignee()
    {
        var result = await new TaskQueries(new FakeStore()).GetAsync(TaskId, Admin, true);

        Assert.Equal("AI Agent", result.Value.AssigneeDisplayName);
        Assert.Equal("Ada", result.Value.ReporterDisplayName);
    }

    [Theory]
    [InlineData("admin", true)]
    [InlineData("member", true)]
    [InlineData("outsider", false)]
    public async Task ListsFollowTheProjectVisibilityMatrix(string who, bool visible)
    {
        var queries = new TaskQueries(new FakeStore());
        var (userId, isAdmin) = Caller(who);

        var comments = await queries.ListCommentsAsync(TaskId, userId, isAdmin, 10, null);
        var activity = await queries.ListActivityAsync(TaskId, userId, isAdmin, 10, null);

        Assert.Equal(visible, comments.IsSuccess);
        Assert.Equal(visible, activity.IsSuccess);
        if (!visible)
        {
            Assert.Equal("Tasks.NotFound", comments.Error.Code);
            Assert.Equal("Tasks.NotFound", activity.Error.Code);
        }
    }

    [Fact]
    public async Task ListsMapAMissingTaskToNotFound()
    {
        var queries = new TaskQueries(new FakeStore());

        var comments = await queries.ListCommentsAsync(Guid.NewGuid(), Admin, true, 10, null);
        var activity = await queries.ListActivityAsync(Guid.NewGuid(), Admin, true, 10, null);

        Assert.Equal("Tasks.NotFound", comments.Error.Code);
        Assert.Equal("Tasks.NotFound", activity.Error.Code);
    }

    [Fact]
    public async Task ListCommentsReturnsOldestFirstAcrossPages()
    {
        var queries = new TaskQueries(new FakeStore());

        var first = await queries.ListCommentsAsync(TaskId, Admin, true, 2, null);
        var second = await queries.ListCommentsAsync(TaskId, Admin, true, 2, first.Value.NextCursor);

        Assert.Equal(["c1", "c2"], first.Value.Items.Select(c => c.Body));
        Assert.NotNull(first.Value.NextCursor);
        Assert.Equal(["c3"], second.Value.Items.Select(c => c.Body));
        Assert.Null(second.Value.NextCursor);
    }

    [Fact]
    public async Task ListActivityReturnsNewestFirstAcrossPages()
    {
        var queries = new TaskQueries(new FakeStore());

        var first = await queries.ListActivityAsync(TaskId, Admin, true, 2, null);
        var second = await queries.ListActivityAsync(TaskId, Admin, true, 2, first.Value.NextCursor);

        Assert.Equal(["a3", "a2"], first.Value.Items.Select(a => a.Data));
        Assert.Equal(["a1"], second.Value.Items.Select(a => a.Data));
        Assert.Null(second.Value.NextCursor);
    }

    [Fact]
    public async Task ListActivityReturnsOnePageWithoutCursorWhenItFits()
    {
        var page = await new TaskQueries(new FakeStore()).ListActivityAsync(TaskId, Admin, true, 3, null);

        Assert.Equal(3, page.Value.Items.Count);
        Assert.Null(page.Value.NextCursor);
    }

    [Fact]
    public async Task ListActivityExposesAgentActorsWithTheAgentDisplayName()
    {
        var page = await new TaskQueries(new FakeStore()).ListActivityAsync(TaskId, Admin, true, 10, null);

        var agent = page.Value.Items.Single(a => a.ActorKind == ActorKind.Agent);
        Assert.Equal("AI Agent", agent.ActorDisplayName);
        Assert.Equal(7, agent.TokensIn);
    }

    [Theory]
    [InlineData("not base64!")]
    [InlineData("eDoxMA==")]
    [InlineData("bzotMQ==")]
    public async Task ListsRejectAMalformedCursor(string cursor)
    {
        var queries = new TaskQueries(new FakeStore());

        var comments = await queries.ListCommentsAsync(TaskId, Admin, true, 10, cursor);
        var activity = await queries.ListActivityAsync(TaskId, Admin, true, 10, cursor);

        Assert.Equal("Tasks.CursorInvalid", comments.Error.Code);
        Assert.Equal("Tasks.CursorInvalid", activity.Error.Code);
    }

    private static (Guid UserId, bool IsAdmin) Caller(string who) => who switch
    {
        "admin" => (Admin, true),
        "member" => (Member, false),
        _ => (Outsider, false),
    };

    // Models the project grant rule: the task is visible to admins and to the one member with a team on its project.
    private sealed class FakeStore : ITaskReadStore
    {
        private static bool Visible(Guid taskId, Guid userId, bool isAdmin) => taskId == TaskId && (isAdmin || userId == Member);

        public Task<TaskDetailReadModel?> GetAsync(Guid taskId, Guid userId, bool isAdmin, CancellationToken cancellationToken) =>
            Task.FromResult(Visible(taskId, userId, isAdmin)
                ? new TaskDetailReadModel(TaskId, Guid.NewGuid(), "TaskPilot", "TP", "TP-1", 1, "Title", "Body", TaskStatus.Doing, 1,
                    1, ActorKind.Human, Guid.NewGuid(), "Ada", ActorKind.Agent, null, "AI Agent", 3, null, false, null, null,
                    Start, Start, null, [], [])
                : null);

        public Task<IReadOnlyList<CommentReadModel>?> ListCommentsAsync(Guid taskId, Guid userId, bool isAdmin, int skip, int take,
            CancellationToken cancellationToken)
        {
            if (!Visible(taskId, userId, isAdmin)) return Task.FromResult<IReadOnlyList<CommentReadModel>?>(null);
            // Stored out of order on purpose: the store contract is oldest first, so sort like the real query.
            var all = new[] { Comment("c3", 3), Comment("c1", 1), Comment("c2", 2) }.OrderBy(c => c.CreatedAt).ToList();
            return Task.FromResult<IReadOnlyList<CommentReadModel>?>(all.Skip(skip).Take(take).ToList());
        }

        public Task<CommentReadModel?> GetCommentAsync(Guid taskId, Guid commentId, Guid userId, bool isAdmin,
            CancellationToken cancellationToken) => Task.FromResult<CommentReadModel?>(null);

        public Task<IReadOnlyList<ActivityEntryReadModel>?> ListActivityAsync(Guid taskId, Guid userId, bool isAdmin, int skip,
            int take, CancellationToken cancellationToken)
        {
            if (!Visible(taskId, userId, isAdmin)) return Task.FromResult<IReadOnlyList<ActivityEntryReadModel>?>(null);
            var all = new[] { Entry("a1", 1, ActorKind.Human), Entry("a3", 3, ActorKind.Agent), Entry("a2", 2, ActorKind.Human) }
                .OrderByDescending(a => a.OccurredAt).ToList();
            return Task.FromResult<IReadOnlyList<ActivityEntryReadModel>?>(all.Skip(skip).Take(take).ToList());
        }

        private static CommentReadModel Comment(string body, int minute) => new(Guid.NewGuid(), TaskId, ActorKind.Human,
            Guid.NewGuid(), "Ada", body, Start.AddMinutes(minute), null, null);

        private static ActivityEntryReadModel Entry(string data, int minute, ActorKind kind) => new(Guid.NewGuid(), TaskId, kind,
            kind == ActorKind.Human ? Guid.NewGuid() : null, kind == ActorKind.Human ? "Ada" : "AI Agent",
            ActivityType.CommentAdded, data, kind == ActorKind.Agent ? 7 : null, kind == ActorKind.Agent ? 9 : null,
            Start.AddMinutes(minute), kind == ActorKind.Agent ? "qwen2.5:3b" : null, kind == ActorKind.Agent ? 0m : null);
    }
}
