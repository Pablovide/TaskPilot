using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// TaskLinkRemoved to ActivityType.LinkRemoved, same data as LinkAdded. The target task still exists after the link is gone, so
/// the key resolves the same way (C13, ADR 0089).
/// </summary>
public sealed class TaskLinkRemovedActivityHandler(
    IActivityEntryRepository activity, ITaskItemRepository tasks, IProjectRepository projects)
    : IDomainEventHandler<TaskLinkRemoved>
{
    public async Task<Result> HandleAsync(TaskLinkRemoved domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var targetKey = await ActivityEntryWriter.ResolveTargetKeyAsync(
            tasks, projects, domainEvent.TaskItemId, domainEvent.TargetTaskId, cancellationToken);

        return await ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.By, ActivityType.LinkRemoved,
            ActivityData.Link(domainEvent.LinkId, domainEvent.TargetTaskId, targetKey, domainEvent.LinkType),
            domainEvent.OccurredAt, cancellationToken);
    }
}
