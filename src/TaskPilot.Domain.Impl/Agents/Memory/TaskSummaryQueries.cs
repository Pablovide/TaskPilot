using System.Globalization;
using System.Text;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Domain.Agents.Memory;

public sealed class TaskSummaryQueries(ProjectAccessGuard access)
{
    public async Task<Result<ReadPage<TaskSummary>>> ListAsync(TaskItemId taskId, int limit, string? cursor, CancellationToken ct = default)
    {
        var accessible = await access.GetTaskAsync(taskId, ct);
        if (accessible.IsFailure) return Result.Failure<ReadPage<TaskSummary>>(accessible.Error);
        if (!TryOffset(cursor, out var offset)) return Result.Failure<ReadPage<TaskSummary>>(TaskErrors.CursorInvalid);
        var rows = accessible.Value.Task.Summaries.OrderByDescending(s => s.At).ThenByDescending(s => s.Id.Value).Skip(offset).Take(limit + 1).ToList();
        var next = rows.Count > limit ? Convert.ToBase64String(Encoding.UTF8.GetBytes($"o:{offset + limit}")) : null;
        return Result.Success(new ReadPage<TaskSummary>(rows.Take(limit).ToList(), next));
    }

    private static bool TryOffset(string? cursor, out int offset)
    {
        offset = 0;
        if (string.IsNullOrEmpty(cursor)) return true;
        try
        {
            var value = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            return value.StartsWith("o:", StringComparison.Ordinal)
                && int.TryParse(value.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out offset) && offset >= 0;
        }
        catch (FormatException) { return false; }
    }
}
