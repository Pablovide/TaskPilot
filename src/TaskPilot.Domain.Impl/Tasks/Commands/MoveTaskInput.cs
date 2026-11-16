using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>MoveTask input (K5, K6): <see cref="Position"/> absent appends to the target column; <see cref="Score"/> only on Backlog to ToDo.</summary>
public sealed record MoveTaskInput(TaskStatus To, decimal? Position, int? Score);
