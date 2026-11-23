using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>A link from another task of the same project to this one; <c>Id</c> is the link id on the source task (C9).</summary>
public sealed record IncomingTaskLinkDto(
    Guid Id, Guid SourceTaskId, string SourceKey, string SourceTitle, TaskStatus SourceStatus, LinkType LinkType);
