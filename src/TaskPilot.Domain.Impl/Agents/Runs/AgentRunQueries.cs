using System.Globalization;
using System.Text;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Domain.Agents.Runs;

public sealed class AgentRunQueries(ProjectAccessGuard access, IAgentRunRepository runs, IOptimisticUnitOfWork unitOfWork)
{
    public async Task<Result<ReadPage<AgentRun>>> ListAsync(TaskItemId taskId, int limit, string? cursor,
        AgentRunStatus? status, CancellationToken ct = default)
    {
        var task = await access.GetTaskAsync(taskId, ct);
        if (task.IsFailure) return Result.Failure<ReadPage<AgentRun>>(task.Error);
        if (task.Value.Project.Archived) { /* reads remain available on archived projects */ }
        if (!TryOffset(cursor, out var offset)) return Result.Failure<ReadPage<AgentRun>>(TaskErrors.CursorInvalid);
        var all = await runs.GetByTaskAsync(taskId, ct);
        var filtered = all.Where(r => status is null || r.Status == status).OrderByDescending(r => r.QueuedAt).ThenByDescending(r => r.Id.Value).ToList();
        var rows = filtered.Skip(offset).Take(limit + 1).ToList();
        var next = rows.Count > limit ? Convert.ToBase64String(Encoding.UTF8.GetBytes($"o:{offset + limit}")) : null;
        return Result.Success(new ReadPage<AgentRun>(rows.Take(limit).ToList(), next));
    }

    public async Task<Result<AgentRun>> GetAsync(AgentRunId id, CancellationToken ct = default)
    {
        var loaded = await LoadAccessibleAsync(id, ct);
        return loaded.IsFailure ? Result.Failure<AgentRun>(loaded.Error) : Result.Success(loaded.Value.Run);
    }

    public async Task<Result<(AgentRun Run, string TaskKey)>> GetProposalAsync(AgentRunId id, CancellationToken ct = default)
    {
        var run = await runs.GetByIdAsync(id, ct);
        if (run is null) return Result.Failure<(AgentRun, string)>(TaskErrors.NotFound);
        var accessible = await access.GetTaskAsync(run.TaskItemId, ct);
        if (accessible.IsFailure) return Result.Failure<(AgentRun, string)>(accessible.Error);
        if (run.Proposal is null) return Result.Failure<(AgentRun, string)>(AgentErrors.ProposalNotFound);
        return Result.Success((run, $"{accessible.Value.Project.Key.Value}-{accessible.Value.Task.Number.Value}"));
    }

    public async Task<Result<(AgentRun Run, Project Project)>> LoadAccessibleAsync(AgentRunId id, CancellationToken ct = default)
    {
        var run = await runs.GetByIdAsync(id, ct);
        if (run is null) return Result.Failure<(AgentRun, Project)>(TaskErrors.NotFound);
        var task = await access.GetTaskAsync(run.TaskItemId, ct);
        return task.IsFailure
            ? Result.Failure<(AgentRun, Project)>(task.Error)
            : Result.Success((run, task.Value.Project));
    }

    internal Task<Result> SaveRunAsync(AgentRun run, CancellationToken ct) => unitOfWork.SaveCheckedAsync(ct);

    internal void DiscardChanges() => unitOfWork.DiscardChanges();

    private static bool TryOffset(string? cursor, out int offset)
    {
        offset = 0;
        if (string.IsNullOrEmpty(cursor)) return true;
        try
        {
            var value = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            return value.StartsWith("o:", StringComparison.Ordinal)
                && int.TryParse(value.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out offset)
                && offset >= 0;
        }
        catch (FormatException) { return false; }
    }
}
