using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects;

namespace TaskPilot.Domain.Tasks.Queries;

public sealed class BoardQueries(IBoardReadStore store)
{
    // DECISION: the wire status tag is the domain TaskStatus enum; blocked state remains a separate flag.
    private static readonly TaskPilot.Domain.Tasks.TaskItems.TaskStatus[] BoardStatuses =
    [ TaskPilot.Domain.Tasks.TaskItems.TaskStatus.Backlog, TaskPilot.Domain.Tasks.TaskItems.TaskStatus.ToDo,
      TaskPilot.Domain.Tasks.TaskItems.TaskStatus.Doing, TaskPilot.Domain.Tasks.TaskItems.TaskStatus.Review,
      TaskPilot.Domain.Tasks.TaskItems.TaskStatus.Done ];

    public async Task<Result<BoardReadModel>> GetAsync(Guid projectId, Guid userId, bool isAdmin,
        CancellationToken cancellationToken = default)
    {
        var board = await store.GetForUserAsync(projectId, userId, isAdmin, cancellationToken);
        if (board is null) return Result.Failure<BoardReadModel>(ProjectErrors.NotFound);
        return Result.Success(board with
        {
            Columns = BoardStatuses.Select(status => new BoardColumnReadModel(status,
                board.Columns.Where(column => column.Status == status).SelectMany(column => column.Tasks)
                    .OrderBy(task => task.Position).ThenBy(task => task.Number).ToList())).ToList(),
        });
    }

    public static IReadOnlyList<TaskPilot.Domain.Tasks.TaskItems.TaskStatus> ColumnOrder => BoardStatuses;
}
