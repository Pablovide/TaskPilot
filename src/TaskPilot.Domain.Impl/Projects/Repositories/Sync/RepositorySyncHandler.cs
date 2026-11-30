using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Projects.Repositories.Sync;

/// <summary>
/// The application logic of the Worker's repository queue (3.5b C9, G4). No actor and no access check: the Api authorized the
/// request before it published. A business failure is recorded on the link and returned as handled; every exception (database,
/// disk, broken native library) propagates, and the consumer applies its retry and dead-letter policy.
/// One instance handles one message in one unit of work. <c>now</c> is a parameter (B12); it is a function because a sync ends
/// long after its message arrives and the stored time is the end.
/// </summary>
public sealed class RepositorySyncHandler(
    IProjectRepository projects,
    IRepositoryCloneStore cloneStore,
    IRepositoryUrlPolicy urlPolicy,
    IOptimisticUnitOfWork unitOfWork)
{
    public async Task<RepositorySyncHandling> HandleAsync(
        SyncRepository message, Func<DateTimeOffset> now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(now);

        var project = await projects.GetByIdAsync(message.ProjectId, cancellationToken);
        if (project is null || project.MarkSyncStarted(message.LinkId) == SyncTransition.Stale)
        {
            return RepositorySyncHandling.Stale;
        }

        // Taken before the save and the long call: this is the repository this sync is about.
        var link = project.RepositoryLink!;
        var target = new RepositorySyncTarget(project.Id, link.Id, link.Url, link.DefaultBranch, link.Credential);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // The allow-list may have changed since the link was saved (C9).
        if (urlPolicy.EnsureAllowed(target.Url).IsFailure)
        {
            return await RecordFailureAsync(message, RepositorySyncFailure.HostNotAllowed, now, cancellationToken);
        }

        var synced = await cloneStore.SyncAsync(target, cancellationToken);
        if (synced.IsFailure)
        {
            return RepositorySyncFailures.TryGetFailure(synced.Error, out var reason)
                ? await RecordFailureAsync(message, reason, now, cancellationToken)
                : throw new InvalidOperationException($"The clone store returned an unknown error code '{synced.Error.Code}'.");
        }

        var current = await ReloadAsync(message.ProjectId, cancellationToken);
        var outcome = synced.Value;
        if (current is null || current.RecordSyncSucceeded(
                message.LinkId, outcome.HeadCommit, outcome.SizeBytes, outcome.Branches, now()) == SyncTransition.Stale)
        {
            return RepositorySyncHandling.Stale;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RepositorySyncHandling.Succeeded;
    }

    public async Task<RepositorySyncHandling> HandleAsync(DeleteRepositoryClone message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        // DECISION (WS2): a delete that names the current link of the project is dropped. The Api only publishes it after an
        // unlink has committed, so such a message is wrong, and obeying it would remove the clone the context provider reads.
        var project = await projects.GetByIdAsync(message.ProjectId, cancellationToken);
        if (project?.RepositoryLink?.Id == message.LinkId)
        {
            return RepositorySyncHandling.Stale;
        }

        await cloneStore.DeleteAsync(message.ProjectId, message.LinkId, cancellationToken);
        return RepositorySyncHandling.Deleted;
    }

    /// <summary>
    /// Called when a sync message is about to be dead-lettered after infrastructure failures: records a failure so that the link
    /// does not stay Queued or Syncing, which would make "Sync now" refuse to queue it again.
    /// </summary>
    // DECISION (WS2): the reason is "Network error", the most generic of the fixed messages (G4 allows no other text).
    public async Task<RepositorySyncHandling> AbandonAsync(
        SyncRepository message, Func<DateTimeOffset> now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(now);

        var project = await ReloadAsync(message.ProjectId, cancellationToken);
        if (project?.RepositoryLink is not { } link || link.Id != message.LinkId
            || link.SyncStatus is not (SyncStatus.Queued or SyncStatus.Syncing))
        {
            return RepositorySyncHandling.Stale;
        }

        // The domain accepts a failure only while Syncing; the first attempt may not have got that far.
        project.MarkSyncStarted(link.Id);
        project.RecordSyncFailed(link.Id, RepositorySyncFailure.NetworkError, now());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RepositorySyncHandling.Failed;
    }

    private async Task<RepositorySyncHandling> RecordFailureAsync(
        SyncRepository message, RepositorySyncFailure reason, Func<DateTimeOffset> now, CancellationToken cancellationToken)
    {
        var current = await ReloadAsync(message.ProjectId, cancellationToken);
        if (current is null || current.RecordSyncFailed(message.LinkId, reason, now()) == SyncTransition.Stale)
        {
            return RepositorySyncHandling.Stale;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RepositorySyncHandling.Failed;
    }

    // The stale guard of the domain only works on current data, and the link has no concurrency token (ADR 0103).
    private Task<Project?> ReloadAsync(ProjectId projectId, CancellationToken cancellationToken)
    {
        unitOfWork.DiscardChanges();
        return projects.GetByIdAsync(projectId, cancellationToken);
    }
}
