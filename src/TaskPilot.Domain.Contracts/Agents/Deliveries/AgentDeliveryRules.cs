using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The delivery rules that the hand-over, the run retry, the delivery retry and the Worker share (G3, C6, C8, C9). Pure: the caller
/// loads the link and the deliveries. Without agent push nothing here refuses a hand-over or a run retry.
/// </summary>
public static class AgentDeliveryRules
{
    /// <summary>
    /// True when a run that just succeeded gets a delivery (G1, C8): a pipeline run with a proposal, in a project that is not
    /// archived and whose link allows agents to push.
    /// </summary>
    public static bool ShouldDeliver(AgentRun run, Project project)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(project);
        return run is { Kind: AgentRunKind.Pipeline, Status: AgentRunStatus.Succeeded, Proposal: not null }
            && !project.Archived
            && project.RepositoryLink is { AllowAgentPush: true };
    }

    /// <summary>
    /// The branch rule (400): with agent push enabled the working branch is not a default branch, compared exactly: neither the one
    /// of the link nor the one the remote named at its last sync (SA-2). A task
    /// without a working branch passes; that is another rule.
    /// </summary>
    public static Result CheckBranch(RepositoryLink? link, BranchName? workingBranch) =>
        link is { AllowAgentPush: true } && workingBranch is not null && link.IsDefaultBranch(workingBranch)
            ? Result.Failure(AgentErrors.WorkingBranchIsDefault)
            : Result.Success();

    /// <summary>
    /// The two pre-checks of a hand-over and a run retry (409), after <c>Projects.RepositoryNotSynced</c>: a delivery of the task is
    /// in progress, or the clone is older than the last agent commit on this branch or than the conflict that ended the newest
    /// delivery of the task. A run that starts from that clone would end as a conflict (again).
    /// </summary>
    /// <param name="link">The project's link; null and a link without agent push refuse nothing.</param>
    /// <param name="workingBranch">The branch the new run will work on.</param>
    /// <param name="latestOfTask">The newest delivery of the task (<see cref="IAgentDeliveryRepository.GetLatestByTaskAsync"/>).</param>
    /// <param name="latestPush">The newest push of any task to this link and branch (<see cref="IAgentDeliveryRepository.GetLatestPushAsync"/>).</param>
    /// <param name="now">The current time.</param>
    /// <param name="staleAfter"><see cref="AgentDeliveryTiming.StaleAfter"/>.</param>
    public static Result CheckNewRun(
        RepositoryLink? link,
        BranchName workingBranch,
        AgentDelivery? latestOfTask,
        AgentDelivery? latestPush,
        DateTimeOffset now,
        TimeSpan staleAfter)
    {
        ArgumentNullException.ThrowIfNull(workingBranch);
        if (link is not { AllowAgentPush: true })
        {
            return Result.Success();
        }

        if (latestOfTask is not null && latestOfTask.RepositoryLinkId == link.Id && latestOfTask.IsInProgress(now, staleAfter))
        {
            return Result.Failure(AgentErrors.DeliveryInProgress);
        }

        // A conflict is final, so its last change is the time of the save that also queued the sync.
        var missesConflict = latestOfTask is { Status: AgentDeliveryStatus.Conflict }
            && latestOfTask.RepositoryLinkId == link.Id
            && IsAfterLastSync(link, latestOfTask.UpdatedAt);
        var missesPush = latestPush is { PushedAt: { } pushedAt }
            && latestPush.RepositoryLinkId == link.Id
            && latestPush.Branch == workingBranch
            && IsAfterLastSync(link, pushedAt);
        return missesConflict || missesPush ? Result.Failure(AgentErrors.DeliveredCommitNotSynced) : Result.Success();
    }

    /// <summary>
    /// The checks of <c>RetryAgentRunDelivery</c> after the 404s, in the order of C9: archived project, not retryable (none, in
    /// progress, Delivered, Conflict, not the newest of its task), agent push not enabled, active run on the task.
    /// </summary>
    /// <param name="project">The project of the run.</param>
    /// <param name="delivery">The delivery of the run; null when it has none.</param>
    /// <param name="latestOfTask">The newest delivery of the task. An older one stays as it is: its retry could put an older change on
    /// top of a newer one, and a hand-over looks only at the newest.</param>
    /// <param name="taskHasActiveRun">True while a run of the task is Queued or Running.</param>
    /// <param name="now">The current time.</param>
    /// <param name="staleAfter"><see cref="AgentDeliveryTiming.StaleAfter"/>.</param>
    // DECISION (ADR 0164): a project that is linked to another repository by now (a new link, or a new URL of the
    // same one, SA-1) answers PushNotEnabled as well: the permission this delivery was made under no longer exists, and the Worker
    // would refuse it with the same meaning (C8).
    public static Result CheckRetry(
        Project project,
        AgentDelivery? delivery,
        AgentDelivery? latestOfTask,
        bool taskHasActiveRun,
        DateTimeOffset now,
        TimeSpan staleAfter)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (project.Archived)
        {
            return Result.Failure(ProjectErrors.Archived);
        }

        if (delivery is null || delivery.Id != latestOfTask?.Id || !delivery.CanBeRetried(now, staleAfter))
        {
            return Result.Failure(AgentErrors.DeliveryNotRetryable);
        }

        if (project.RepositoryLink is not { AllowAgentPush: true } link || !delivery.IsFor(link))
        {
            return Result.Failure(AgentErrors.PushNotEnabled);
        }

        return taskHasActiveRun ? Result.Failure(AgentErrors.RunAlreadyActive) : Result.Success();
    }

    private static bool IsAfterLastSync(RepositoryLink link, DateTimeOffset at) => link.LastSyncedAt is not { } syncedAt || at > syncedAt;
}
