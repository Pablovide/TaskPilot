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

        var project = await ApplyAndSaveAsync(
            message.ProjectId, current => current.MarkSyncStarted(message.LinkId, now()) == SyncTransition.Applied,
            reload: false, cancellationToken);
        if (project is null)
        {
            return RepositorySyncHandling.Stale;
        }

        // Taken before the long call: this is the repository this sync is about.
        var link = project.RepositoryLink!;
        var target = new RepositorySyncTarget(project.Id, link.Id, link.Url, link.DefaultBranch, link.Credential);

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

        var outcome = synced.Value;
        var recorded = await ApplyAndSaveAsync(
            message.ProjectId,
            current => current.RecordSyncSucceeded(
                message.LinkId, outcome.HeadCommit, outcome.SizeBytes, outcome.Branches, now(), outcome.RemoteDefaultBranch)
                == SyncTransition.Applied,
            reload: true, cancellationToken);
        return recorded is null ? RepositorySyncHandling.Stale : RepositorySyncHandling.Succeeded;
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

        var recorded = await ApplyAndSaveAsync(
            message.ProjectId,
            project =>
            {
                if (project.RepositoryLink is not { } link || link.Id != message.LinkId
                    || link.SyncStatus is not (SyncStatus.Queued or SyncStatus.Syncing))
                {
                    return false;
                }

                // The domain accepts a failure only while Syncing; the first attempt may not have got that far.
                var at = now();
                project.MarkSyncStarted(link.Id, at);
                project.RecordSyncFailed(link.Id, RepositorySyncFailure.NetworkError, at);
                return true;
            },
            reload: true, cancellationToken);
        return recorded is null ? RepositorySyncHandling.Stale : RepositorySyncHandling.Failed;
    }

    private async Task<RepositorySyncHandling> RecordFailureAsync(
        SyncRepository message, RepositorySyncFailure reason, Func<DateTimeOffset> now, CancellationToken cancellationToken)
    {
        var recorded = await ApplyAndSaveAsync(
            message.ProjectId,
            current => current.RecordSyncFailed(message.LinkId, reason, now()) == SyncTransition.Applied,
            reload: true, cancellationToken);
        return recorded is null ? RepositorySyncHandling.Stale : RepositorySyncHandling.Failed;
    }

    // The stale guard of the domain only works on current data, so a report reloads first (reload: true). The link's
    // concurrency token catches a write made between that load and the save (review 1 R1-05): the change is applied once more
    // to freshly loaded data, where the guard judges it again. Null means stale: it no longer applies, or the save was lost
    // twice. The message is then acknowledged; a link left Queued or Syncing recovers through the stale rule (ADR 0103).
    private async Task<Project?> ApplyAndSaveAsync(
        ProjectId projectId, Func<Project, bool> apply, bool reload, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (reload || attempt > 0)
            {
                unitOfWork.DiscardChanges();
            }

            var project = await projects.GetByIdAsync(projectId, cancellationToken);
            if (project is null || !apply(project))
            {
                return null;
            }

            if ((await unitOfWork.SaveCheckedAsync(cancellationToken)).IsSuccess)
            {
                return project;
            }
        }

        unitOfWork.DiscardChanges();
        return null;
    }
}
