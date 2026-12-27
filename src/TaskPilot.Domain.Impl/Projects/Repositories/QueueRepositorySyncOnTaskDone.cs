using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Projects.Repositories;

/// <summary>Queues a repository sync when a task enters Done, in the same unit of work as the move.</summary>
public sealed class QueueRepositorySyncOnTaskDone(
    IProjectRepository projects,
    ITaskItemRepository tasks,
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
        if (pending && !link.IsSyncStale(domainEvent.OccurredAt, timing.StaleAfter))
        {
            return Result.Success();
        }

        project.MarkSyncQueued(link.Id, domainEvent.OccurredAt);
        await projects.UpdateAsync(project, cancellationToken);
        messages.Add(new SyncRepository(project.Id, link.Id, domainEvent.OccurredAt));
        return Result.Success();
    }
}
