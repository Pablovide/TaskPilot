using System.Globalization;
using System.Text;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks.Queries;

public sealed class TaskQueries(ITaskReadStore store)
{
    public async Task<Result<TaskDetailReadModel>> GetAsync(Guid taskId, Guid userId, bool isAdmin,
        CancellationToken cancellationToken = default)
    {
        var task = await store.GetAsync(taskId, userId, isAdmin, cancellationToken);
        return task is null ? Result.Failure<TaskDetailReadModel>(TaskErrors.NotFound) : Result.Success(task);
    }

    public async Task<Result<ReadPage<CommentReadModel>>> ListCommentsAsync(Guid taskId, Guid userId, bool isAdmin, int limit,
        string? cursor, CancellationToken cancellationToken = default)
    {
        if (!TryDecode(cursor, out var skip)) return Result.Failure<ReadPage<CommentReadModel>>(TaskErrors.CursorInvalid);
        var rows = await store.ListCommentsAsync(taskId, userId, isAdmin, skip, limit + 1, cancellationToken);
        return rows is null ? Result.Failure<ReadPage<CommentReadModel>>(TaskErrors.NotFound) : Result.Success(Page(rows, skip, limit));
    }

    public async Task<Result<ReadPage<ActivityEntryReadModel>>> ListActivityAsync(Guid taskId, Guid userId, bool isAdmin, int limit,
        string? cursor, CancellationToken cancellationToken = default)
    {
        if (!TryDecode(cursor, out var skip)) return Result.Failure<ReadPage<ActivityEntryReadModel>>(TaskErrors.CursorInvalid);
        var rows = await store.ListActivityAsync(taskId, userId, isAdmin, skip, limit + 1, cancellationToken);
        return rows is null ? Result.Failure<ReadPage<ActivityEntryReadModel>>(TaskErrors.NotFound) : Result.Success(Page(rows, skip, limit));
    }

    // DECISION: the cursor is an opaque base64 offset ("o:<n>"); the store fetches limit + 1 rows to know whether a next page exists.
    private static ReadPage<T> Page<T>(IReadOnlyList<T> rows, int skip, int limit) =>
        rows.Count > limit
            ? new ReadPage<T>(rows.Take(limit).ToList(), Convert.ToBase64String(Encoding.UTF8.GetBytes($"o:{skip + limit}")))
            : new ReadPage<T>(rows, null);

    private static bool TryDecode(string? cursor, out int skip)
    {
        skip = 0;
        if (string.IsNullOrEmpty(cursor)) return true;
        try
        {
            var text = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            return text.StartsWith("o:", StringComparison.Ordinal)
                && int.TryParse(text.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out skip);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
