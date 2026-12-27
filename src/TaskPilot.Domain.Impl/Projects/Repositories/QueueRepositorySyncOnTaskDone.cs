using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Projects.Repositories;

/// <summary>
/// Queues a repository sync when a task enters Done, in the same unit of work as the move, and records the request on the task's
/// timeline, also when a pending sync already covers it.
/// </summary>
public sealed class QueueRepositorySyncOnTaskDone(
    IProjectRepository projects,
    ITaskItemRepository tasks,
    IActivityEntryRepository activity,
    IPostCommitMessages messages,
    RepositorySyncTiming timing) : IDomainEventHandler<TaskStatusChanged>
{
    public async Task<Result> HandleAsync(TaskStatusChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.To != TaskStatus.Done)
        {
            return Result.Success();
        }

        var task = await tasks.GetByIdAsync(domainEvent.TaskItemId, cancellationToken);
        if (task is null)
        {
            return Result.Success();
        }

        var project = await projects.GetByIdAsync(task.ProjectId, cancellationToken);
        if (project is null || project.Archived || project.RepositoryLink is not { } link)
        {
            return Result.Success();
        }

        var pending = link.SyncStatus is SyncStatus.Queued or SyncStatus.Syncing;
        var coalesced = pending && !link.IsSyncStale(domainEvent.OccurredAt, timing.StaleAfter);
        if (!coalesced)
        {
            project.MarkSyncQueued(link.Id, domainEvent.OccurredAt);
            await projects.UpdateAsync(project, cancellationToken);
            messages.Add(new SyncRepository(project.Id, link.Id, domainEvent.OccurredAt));
        }

        return await ActivityEntryWriter.AddAsync(
            activity, task.Id, domainEvent.ChangedBy, ActivityType.RepositorySyncRequested,
            ActivityData.RepositorySyncRequested(coalesced), domainEvent.OccurredAt, cancellationToken);
    }
}
