using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record BoardColumn(TaskStatus Status, IReadOnlyList<TaskCard> Tasks);
