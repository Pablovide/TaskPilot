using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record MoveTaskRequest
{
    public required TaskStatus To { get; init; }

    public double? Position { get; init; }
}
