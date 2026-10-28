using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tasks.Queries;

public sealed record BoardColumnReadModel(TaskStatus Status, IReadOnlyList<TaskCardReadModel> Tasks);
