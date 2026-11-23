using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>A link from a task to another task, with the target's key, title and status (C9).</summary>
public sealed record TaskLinkDto(Guid Id, Guid TargetTaskId, LinkType LinkType, string TargetKey, string TargetTitle, TaskStatus TargetStatus);
