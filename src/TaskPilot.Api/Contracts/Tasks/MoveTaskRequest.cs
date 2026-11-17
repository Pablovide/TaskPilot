using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record MoveTaskRequest
{
    public required TaskStatus To { get; init; }

    public double? Position { get; init; }

    /// <summary>Story points (1, 2, 3, 5, 8, 13). Required for Backlog to ToDo, rejected on every other move (K6).</summary>
    public int? Score { get; init; }
}
