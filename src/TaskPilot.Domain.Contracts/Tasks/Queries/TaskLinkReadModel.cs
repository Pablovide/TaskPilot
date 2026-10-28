using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Queries;

public sealed record TaskLinkReadModel(Guid Id, Guid TargetTaskId, LinkType LinkType);
