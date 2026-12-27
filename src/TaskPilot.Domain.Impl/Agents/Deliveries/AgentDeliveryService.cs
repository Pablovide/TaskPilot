using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// One attempt of a delivery, run by the Worker (ADR 0168): push the commit, record Pushed and queue the sync, make sure that the
/// pull request exists, record Delivered. Every external effect is followed by a save, and every step can be repeated: a crash at
/// any point is picked up by the next attempt without a second commit or pull request.
/// </summary>
/// <remarks>
/// One instance handles one message in one scope. A business failure ends the attempt with a code. An exception (database, disk)
/// and the stop of the Worker leave the attempt open: whoever gets the message next sees that it was already started, and
/// starts the following one (<see cref="AgentDelivery.Interrupt"/>).
/// The delivery's concurrency token decides between two workers: whoever loses a save writes nothing more.
/// </remarks>
public sealed class AgentDeliveryService(
    IAgentDeliveryRepository deliveries,
    IAgentRunRepository runs,
    ITaskItemRepository tasks,
    IProjectRepository projects,
    IDeliveryChangeBuilder changes,
    IRepositoryWriter writer,
    IPullRequestClient pullRequests,
    IRepositoryUrlPolicy urlPolicy,
    IPostCommitMessages messages,
    IOptimisticUnitOfWork unitOfWork,
    IAgentRunLog log,
    AgentDeliveryTiming timing,
    RepositorySyncTiming syncTiming,
    TimeProvider clock)
{
    /// <summary>The Information event of an attempt that ended; the detail is the status and the failure code.</summary>
    public const string FinishedEvent = "Delivery.Finished";

    /// <summary>How often the save of Pushed is tried when the project row changes at the same time (a sync, a settings change).</summary>
    public const int PushedSaveAttempts = 5;

    /// <summary>The wait before the base files are read a second time.</summary>
    public static readonly TimeSpan BuildAgainDelay = TimeSpan.FromSeconds(3);

    public async Task<AgentDeliveryHandling> DeliverAsync(
        DeliverAgentRun message, Func<DateTimeOffset> now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(now);

        var delivery = await deliveries.GetByIdAsync(message.DeliveryId, cancellationToken);
        if (delivery is null)
        {
            return AgentDeliveryHandling.Unknown;
        }

        if (!Owns(message, delivery))
        {
            return AgentDeliveryHandling.Ignored;
        }

        if (delivery.AttemptStartedAt is not null)
        {
            return await RestartAsync(delivery, now, cancellationToken);
        }

        if (delivery.StartAttempt(now()).IsFailure || !await SaveAsync(delivery, cancellationToken))
        {
            return AgentDeliveryHandling.Ignored;
        }

        var run = await runs.GetByIdAsync(delivery.AgentRunId, cancellationToken);
        var task = await tasks.GetByIdAsync(delivery.TaskItemId, cancellationToken);
        var project = await projects.GetByIdAsync(delivery.ProjectId, cancellationToken);
        if (run?.Proposal is null || task is null || project is null)
        {
            return await FailAsync(delivery, AgentDeliveryFailure.Unexpected, now, cancellationToken);
        }

        if (delivery.Status == AgentDeliveryStatus.Pending)
        {
            if (CheckAgain(delivery, project) is { } refused)
            {
                return await FailAsync(delivery, refused, now, cancellationToken);
            }

            Result pushed;
            try
            {
                pushed = await PushAsync(delivery, run, project.RepositoryLink!, now, cancellationToken);
            }
            catch (AgentDeliveryLostException)
            {
                return AgentDeliveryHandling.Ignored;
            }

            if (pushed.IsFailure)
            {
                return await FailAsync(delivery, CodeOf(pushed.Error), now, cancellationToken);
            }

            if (await RecordPushedAsync(message, now) is not { } recorded)
            {
                return AgentDeliveryHandling.Ignored;
            }

            (delivery, project) = recorded;
        }

        // Checked for the second step too: somebody may have switched agent push off during the push, or before a retry.
        return CheckAgain(delivery, project) is { } refusedNow
            ? await FailAsync(delivery, refusedNow, now, cancellationToken)
            : await EnsurePullRequestAsync(delivery, run, task, project, now, cancellationToken);
    }

    private static bool Owns(DeliverAgentRun message, AgentDelivery delivery) =>
        delivery.IsOpen && delivery.Attempt == message.Attempt;

    // The broker delivers a message again only when its worker is gone, and the consumer repeats it after an exception.
    private async Task<AgentDeliveryHandling> RestartAsync(
        AgentDelivery delivery, Func<DateTimeOffset> now, CancellationToken cancellationToken)
    {
        if (delivery.Interrupt(now()).IsFailure)
        {
            return AgentDeliveryHandling.Ignored;
        }

        if (delivery.IsOpen)
        {
            messages.Add(new DeliverAgentRun(delivery.Id, delivery.Attempt));
        }

        if (!await SaveAsync(delivery, cancellationToken))
        {
            return AgentDeliveryHandling.Ignored;
        }

        if (delivery.IsOpen)
        {
            return AgentDeliveryHandling.Restarted;
        }

        LogFinished(delivery);
        return AgentDeliveryHandling.Finished;
    }

    // C8: the project may have changed since the run succeeded, and since the last attempt.
    private AgentDeliveryFailure? CheckAgain(AgentDelivery delivery, Project project)
    {
        if (project.Archived
            || project.RepositoryLink is not { AllowAgentPush: true, Credential: not null } link
            || link.Id != delivery.RepositoryLinkId)
        {
            return AgentDeliveryFailure.PushNotAllowed;
        }

        // DECISION (ADR 0168): the target counts too. When the default branch changed after the run, the old one is still a branch
        // the agent was never meant to push to.
        if (delivery.Branch == link.DefaultBranch || delivery.Branch == delivery.TargetBranch)
        {
            return AgentDeliveryFailure.DefaultBranchRefused;
        }

        return urlPolicy.EnsureAllowed(link.Url).IsFailure ? AgentDeliveryFailure.HostNotAllowed : null;
    }

    private async Task<Result> PushAsync(
        AgentDelivery delivery, AgentRun run, RepositoryLink link, Func<DateTimeOffset> now, CancellationToken cancellationToken)
    {
        var target = new RepositoryPushTarget(
            delivery.ProjectId, link.Id, link.Url, link.DefaultBranch, link.Credential!, delivery.Branch);

        // C15: an earlier attempt may have pushed this commit, and then the base is not needed any more.
        if (delivery.CommitSha is { } known)
        {
            var head = await writer.ReadHeadAsync(target, cancellationToken);
            if (head.IsFailure)
            {
                return Result.Failure(head.Error);
            }

            if (head.Value.Commit == known)
            {
                return Result.Success();
            }
        }

        var built = await changes.BuildAsync(run, delivery.ProjectId, cancellationToken);
        if (built.IsFailure && CodeOf(built.Error) == AgentDeliveryFailure.BaseNotAvailable)
        {
            // The builder reads the clone without its lock, so a sync that swaps the folder right now looks like a missing base.
            await Task.Delay(BuildAgainDelay, clock, cancellationToken);
            built = await changes.BuildAsync(run, delivery.ProjectId, cancellationToken);
        }

        if (built.IsFailure)
        {
            return Result.Failure(built.Error);
        }

        var request = new RepositoryPushRequest(
            target, delivery.BaseCommit, built.Value, delivery.CommitSubject, run.Id, run.Model, run.Proposal!.CreatedAt);
        var pushed = await writer.PushAsync(request, SaveCommitAsync, cancellationToken);
        return pushed.IsFailure ? Result.Failure(pushed.Error) : Result.Success();

        // C4: the id is stored before anything is sent. The writer holds the lock of the link meanwhile, so nothing here may start a
        // sync or wait for one.
        async Task SaveCommitAsync(CommitSha commit, CancellationToken ct)
        {
            if (delivery.RecordCommit(commit, now()).IsFailure || !await SaveAsync(delivery, ct))
            {
                throw new AgentDeliveryLostException();
            }
        }
    }

    /// <summary>
    /// Pushed and the sync request in one save (C5), on rows loaded after the push. Null when the delivery belongs to another
    /// attempt by now. The commit is on the remote, so the stop of the Worker does not cancel this.
    /// </summary>
    private async Task<(AgentDelivery Delivery, Project Project)?> RecordPushedAsync(DeliverAgentRun message, Func<DateTimeOffset> now)
    {
        for (var attempt = 0; attempt < PushedSaveAttempts; attempt++)
        {
            unitOfWork.DiscardChanges();
            var delivery = await deliveries.GetByIdAsync(message.DeliveryId, CancellationToken.None);
            var project = delivery is null ? null : await projects.GetByIdAsync(delivery.ProjectId, CancellationToken.None);
            if (delivery is null || project is null || !Owns(message, delivery))
            {
                return null;
            }

            // Read after the load: a sync that ends in between has changed the link, and then this save is lost and repeated.
            var at = now();
            if (delivery.MarkPushed(at).IsFailure)
            {
                return null;
            }

            await QueueSyncAsync(delivery, project, at);
            if (await SaveAsync(delivery, CancellationToken.None))
            {
                return (delivery, project);
            }
        }

        // The next attempt finds the commit at the remote head.
        throw new InvalidOperationException("The push could not be recorded: the project kept changing.");
    }

    private async Task QueueSyncAsync(AgentDelivery delivery, Project project, DateTimeOffset now)
    {
        if (project.RepositoryLink is not { } link || link.Id != delivery.RepositoryLinkId)
        {
            return;
        }

        // C5: only a Queued sync is sure to fetch after the push. DECISION (ADR 0168): its row is written all the same, so that a
        // sync that starts at this moment loses or wins the race visibly; without that write, PushedAt could be later than the end
        // of the very sync that fetched the commit, and the hand-over would stay refused.
        var coalesced = link.SyncStatus == SyncStatus.Queued && !link.IsSyncStale(now, syncTiming.StaleAfter);
        project.MarkSyncQueued(link.Id, now);
        await projects.UpdateAsync(project, CancellationToken.None);
        if (!coalesced)
        {
            messages.Add(new SyncRepository(project.Id, link.Id, now));
        }
    }

    private async Task<AgentDeliveryHandling> EnsurePullRequestAsync(
        AgentDelivery delivery, AgentRun run, TaskItem task, Project project, Func<DateTimeOffset> now, CancellationToken cancellationToken)
    {
        var link = project.RepositoryLink!;
        if (!pullRequests.Supports(link.Url))
        {
            return await FinishAsync(delivery, delivery.MarkDelivered(null, hostSupportsPullRequests: false, now()));
        }

        var proposal = run.Proposal!;
        var request = new PullRequestRequest(
            link.Url, link.Credential!, delivery.Branch, delivery.TargetBranch, delivery.CommitSubject, project.Id, task.Id,
            $"{project.Key.Value}-{task.Number.Value}", run.Id, proposal.Plan, proposal.DesignNotes, proposal.TestSummary, run.Model,
            run.TokenUsage, run.ReportedCostUsd);

        Result<PullRequestReference> ensured;
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            limit.CancelAfter(timing.PullRequestLimit);
            try
            {
                ensured = await pullRequests.EnsureAsync(request, limit.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                ensured = Result.Failure<PullRequestReference>(
                    AgentDeliveryFailures.ToError(AgentDeliveryFailure.PullRequestUnavailable));
            }
        }

        if (ensured.IsSuccess)
        {
            return await FinishAsync(delivery, delivery.MarkDelivered(ensured.Value, hostSupportsPullRequests: true, now()));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var code = CodeOf(ensured.Error);
        return await FinishAsync(
            delivery,
            delivery.FailPullRequest(AgentDeliveryFailures.KeepsPushed(code) ? code : AgentDeliveryFailure.Unexpected, now()));
    }

    private async Task<AgentDeliveryHandling> FailAsync(
        AgentDelivery delivery, AgentDeliveryFailure failure, Func<DateTimeOffset> now, CancellationToken cancellationToken)
    {
        // A port may report the stop of the Worker as a failure of its own; that is not a failure of the delivery.
        cancellationToken.ThrowIfCancellationRequested();
        if (failure == AgentDeliveryFailure.BranchMoved)
        {
            return await FinishAsync(delivery, delivery.MarkConflict(now()));
        }

        return await FinishAsync(
            delivery, delivery.Fail(AgentDeliveryFailures.EndsAsFailed(failure) ? failure : AgentDeliveryFailure.Unexpected, now()));
    }

    private async Task<AgentDeliveryHandling> FinishAsync(AgentDelivery delivery, Result applied)
    {
        if (applied.IsFailure)
        {
            throw new InvalidOperationException($"The delivery refused its result ({applied.Error.Code}).");
        }

        // The result is known: the stop of the Worker must not lose it.
        if (!await SaveAsync(delivery, CancellationToken.None))
        {
            return AgentDeliveryHandling.Ignored;
        }

        LogFinished(delivery);
        return AgentDeliveryHandling.Finished;
    }

    private async Task<bool> SaveAsync(AgentDelivery delivery, CancellationToken cancellationToken)
    {
        await deliveries.UpdateAsync(delivery, cancellationToken);
        return (await unitOfWork.SaveCheckedAsync(cancellationToken)).IsSuccess;
    }

    private void LogFinished(AgentDelivery delivery) => log.Information(
        FinishedEvent, delivery.AgentRunId, delivery.FailureCode is { } code ? $"{delivery.Status} {code}" : delivery.Status.ToString());

    private static AgentDeliveryFailure CodeOf(DomainError error) =>
        AgentDeliveryFailures.TryGetFailure(error, out var failure) ? failure : AgentDeliveryFailure.Unexpected;
}
