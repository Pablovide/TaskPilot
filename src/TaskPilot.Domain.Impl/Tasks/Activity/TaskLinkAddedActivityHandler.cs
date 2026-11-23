using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// TaskLinkAdded to ActivityType.LinkAdded, data <c>{"v":1,"linkId","targetTaskId","targetKey"?,"linkType"}</c>. The key is the
/// source project's key plus the target's number (C13); when it cannot be resolved the entry is written without it (ADR 0089).
/// </summary>
public sealed class TaskLinkAddedActivityHandler(
    IActivityEntryRepository activity, ITaskItemRepository tasks, IProjectRepository projects)
    : IDomainEventHandler<TaskLinkAdded>
{
    public async Task<Result> HandleAsync(TaskLinkAdded domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var targetKey = await ActivityEntryWriter.ResolveTargetKeyAsync(
            tasks, projects, domainEvent.TaskItemId, domainEvent.TargetTaskId, cancellationToken);

        return await ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.By, ActivityType.LinkAdded,
            ActivityData.Link(domainEvent.LinkId, domainEvent.TargetTaskId, targetKey, domainEvent.LinkType),
            domainEvent.OccurredAt, cancellationToken);
    }
}
