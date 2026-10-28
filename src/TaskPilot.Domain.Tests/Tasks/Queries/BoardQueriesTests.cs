using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Common.ValueObjects;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.Queries;

public sealed class BoardQueriesTests
{
    [Fact]
    public async Task GetAsyncReturnsFiveOrderedColumnsIncludingEmptyAndSortsTasks()
    {
        var taskLater = Card(2, 20);
        var taskEarlier = Card(1, 10);
        var store = new BoardStore(new BoardReadModel(Guid.NewGuid(), "Project", "TP",
        [
            new BoardColumnReadModel(TaskStatus.Done, []),
            new BoardColumnReadModel(TaskStatus.Backlog, [taskLater, taskEarlier]),
        ]));

        var result = await new BoardQueries(store).GetAsync(Guid.NewGuid(), Guid.NewGuid(), false);

        Assert.True(result.IsSuccess);
        Assert.Equal([TaskStatus.Backlog, TaskStatus.ToDo, TaskStatus.Doing, TaskStatus.Review, TaskStatus.Done],
            result.Value.Columns.Select(column => column.Status));
        Assert.Equal([1, 2], result.Value.Columns[0].Tasks.Select(task => task.Number));
        Assert.Empty(result.Value.Columns[1].Tasks);
    }

    [Fact]
    public async Task GetAsyncMapsInaccessibleProjectToNotFound()
    {
        var result = await new BoardQueries(new BoardStore(null)).GetAsync(Guid.NewGuid(), Guid.NewGuid(), false);

        Assert.True(result.IsFailure);
        Assert.Equal("Projects.NotFound", result.Error.Code);
    }

    private static TaskCardReadModel Card(int number, decimal position) => new(Guid.NewGuid(), $"TP-{number}", number,
        $"Task {number}", 3, null, null, null, ActorKind.Human, Guid.NewGuid(), TaskStatus.Backlog, false, null, null,
        DateTimeOffset.UnixEpoch, position, 0, 0, 0);

    private sealed class BoardStore(BoardReadModel? board) : IBoardReadStore
    {
        public Task<BoardReadModel?> GetForUserAsync(Guid projectId, Guid userId, bool isAdmin, CancellationToken cancellationToken) =>
            Task.FromResult(board);
    }
}
