using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tasks.Queries;

public sealed record TaskLinkReadModel(Guid Id, Guid TargetTaskId, LinkType LinkType, string TargetKey, string TargetTitle,
    TaskStatus TargetStatus);
