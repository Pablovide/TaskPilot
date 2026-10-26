using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>A link from a task to another task.</summary>
public sealed record TaskLinkDto(Guid Id, Guid TargetTaskId, LinkType LinkType);
