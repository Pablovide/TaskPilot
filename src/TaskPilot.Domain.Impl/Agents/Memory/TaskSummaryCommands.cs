using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Memory;

public sealed class TaskSummaryCommands(ProjectAccessGuard access, ITaskItemRepository tasks, IOptimisticUnitOfWork unitOfWork)
{
    public async Task<Result<TaskSummary>> AddAsync(TaskItemId taskId, UserId author, string? body, SummaryOutcome outcome,
        DateTimeOffset now, CancellationToken ct = default)
    {
        var accessible = await access.GetTaskAsync(taskId, ct);
        if (accessible.IsFailure) return Result.Failure<TaskSummary>(accessible.Error);
        if (!Enum.IsDefined(outcome)) return Result.Failure<TaskSummary>(TaskErrors.SummaryOutcomeRequired);
        var added = accessible.Value.Task.AddSummary(Actor.Human(author), body, outcome, now);
        if (added.IsFailure) return Result.Failure<TaskSummary>(added.Error);
        await tasks.UpdateAsync(accessible.Value.Task, ct);
        var saved = await unitOfWork.SaveCheckedAsync(ct);
        return saved.IsFailure ? Result.Failure<TaskSummary>(saved.Error) : Result.Success(added.Value);
    }
}
