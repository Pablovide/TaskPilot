using TaskPilot.Domain.Common.ValueObjects;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tasks.Queries;

public sealed record BoardReadModel(Guid ProjectId, string ProjectName, string ProjectKey, IReadOnlyList<BoardColumnReadModel> Columns);
