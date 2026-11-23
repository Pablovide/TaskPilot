using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tasks.Queries;

/// <summary>A link from another task (same project) to this one; <see cref="Id"/> is the link id on the source task (C9).</summary>
public sealed record IncomingTaskLinkReadModel(Guid Id, Guid SourceTaskId, string SourceKey, string SourceTitle,
    TaskStatus SourceStatus, LinkType LinkType);
