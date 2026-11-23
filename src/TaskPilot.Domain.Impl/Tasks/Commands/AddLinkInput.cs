using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Commands;

public sealed record AddLinkInput(Guid TaskId, Guid TargetTaskId, LinkType? LinkType);
