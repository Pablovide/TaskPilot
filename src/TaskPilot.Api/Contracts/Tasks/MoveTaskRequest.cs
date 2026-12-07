using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record MoveTaskRequest
{
    public required TaskStatus To { get; init; }

    public double? Position { get; init; }

    /// <summary>Story points (1, 2, 3, 5, 8, 13). Only for Backlog to ToDo (required when the task has no score), rejected on every other move.</summary>
    public int? Score { get; init; }
}
