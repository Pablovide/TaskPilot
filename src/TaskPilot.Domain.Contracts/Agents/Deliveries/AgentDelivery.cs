using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The delivery of one succeeded pipeline run to its Git repository (G1, ADR 0164): one commit on the working branch and one pull
/// request. An aggregate of its own (C3): the run is final when it succeeds, and nothing that happens here changes it.
/// </summary>
/// <remarks>
/// <see cref="Attempt"/> only grows and is part of the message, so a message of an earlier attempt is recognised and ignored. An
/// attempt that a crash or a lost message ended is replaced by <see cref="Interrupt"/>, at most <see cref="MaxAutomaticAttempts"/>
/// in a row; <see cref="Retry"/> is the person's way to start that count again (C7).
/// </remarks>
public sealed class AgentDelivery : AggregateRoot<AgentDeliveryId>
{
    public const int MaxAutomaticAttempts = 3;

    private AgentDelivery()
    {
        RepositoryUrl = null!;
        Branch = null!;
        TargetBranch = null!;
        BaseCommit = null!;
        CommitSubject = null!;
    }

    private AgentDelivery(
        AgentRunId runId,
        TaskItemId taskItemId,
        ProjectId projectId,
        RepositoryLinkId repositoryLinkId,
        RepositoryUrl repositoryUrl,
        BranchName branch,
        BranchName targetBranch,
        CommitSha baseCommit,
        CommitSubject commitSubject,
        DateTimeOffset now)
        : base(AgentDeliveryId.New())
    {
        AgentRunId = runId;
        TaskItemId = taskItemId;
        ProjectId = projectId;
        RepositoryLinkId = repositoryLinkId;
        RepositoryUrl = repositoryUrl;
        Branch = branch;
        TargetBranch = targetBranch;
        BaseCommit = baseCommit;
        CommitSubject = commitSubject;
        Attempt = 1;
        AutomaticAttempts = 1;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public AgentRunId AgentRunId { get; private set; }

    public TaskItemId TaskItemId { get; private set; }

    public ProjectId ProjectId { get; private set; }

    /// <summary>The link the delivery is for. The project may have another one by now; then nothing is pushed (C8).</summary>
    public RepositoryLinkId RepositoryLinkId { get; private set; }

    /// <summary>
    /// The address of the link when the run succeeded. A link keeps its id when its URL changes, so <see cref="IsFor"/> compares both:
    /// a delivery never follows the link to another repository (ADR 0168).
    /// </summary>
    public RepositoryUrl RepositoryUrl { get; private set; }

    /// <summary>The working branch the commit goes to.</summary>
    public BranchName Branch { get; private set; }

    /// <summary>The target of the pull request: the default branch of the link when the run succeeded.</summary>
    public BranchName TargetBranch { get; private set; }

    /// <summary>The parent of the agent's commit.</summary>
    public CommitSha BaseCommit { get; private set; }

    /// <summary>Frozen when the delivery is created (C4).</summary>
    public CommitSubject CommitSubject { get; private set; }

    /// <summary>
    /// The agent's commit, saved BEFORE the push (C4). While the status is Pending it may not be on the remote, so the API shows it
    /// only once <see cref="PushedAt"/> is set.
    /// </summary>
    public CommitSha? CommitSha { get; private set; }

    public int? PullRequestNumber { get; private set; }

    public Uri? PullRequestUrl { get; private set; }

    public AgentDeliveryStatus Status { get; private set; }

    /// <summary>Set in Conflict and Failed, and in Pushed when only the pull request failed.</summary>
    public AgentDeliveryFailure? FailureCode { get; private set; }

    /// <summary>The current attempt, from 1.</summary>
    public int Attempt { get; private set; }

    /// <summary>Attempts since the delivery was created or last retried by a person, the current one included.</summary>
    public int AutomaticAttempts { get; private set; }

    /// <summary>When a worker began the current attempt; null while its message is on the way.</summary>
    public DateTimeOffset? AttemptStartedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The time of the save that recorded the push (C5): compared with the last successful sync of the link.</summary>
    public DateTimeOffset? PushedAt { get; private set; }

    /// <summary>True while an attempt has work to do: Pending, or Pushed without a failure code.</summary>
    public bool IsOpen => FailureCode is null && Status is (AgentDeliveryStatus.Pending or AgentDeliveryStatus.Pushed);

    // DECISION (ADR 0164): a working branch equal to the target is accepted here. The hand-over refuses it, but the default branch
    // can change while the agent works; the delivery then ends as Failed (DefaultBranchRefused), which the user sees, instead of
    // never existing.
    public static Result<AgentDelivery> Create(
        AgentRunId runId,
        TaskItemId taskItemId,
        ProjectId projectId,
        RepositoryLinkId repositoryLinkId,
        RepositoryUrl repositoryUrl,
        BranchName branch,
        BranchName targetBranch,
        CommitSha baseCommit,
        CommitSubject commitSubject,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(repositoryUrl);
        ArgumentNullException.ThrowIfNull(branch);
        ArgumentNullException.ThrowIfNull(targetBranch);
        ArgumentNullException.ThrowIfNull(baseCommit);
        ArgumentNullException.ThrowIfNull(commitSubject);

        if (runId == default || taskItemId == default || projectId == default || repositoryLinkId == default)
        {
            return Result.Failure<AgentDelivery>(AgentErrors.DeliveryInvalid);
        }

        var delivery = new AgentDelivery(
            runId, taskItemId, projectId, repositoryLinkId, repositoryUrl, branch, targetBranch, baseCommit, commitSubject, now);
        delivery.RaiseChanged(null, now);
        return Result.Success(delivery);
    }

    /// <summary>True when <paramref name="link"/> is the link of this delivery and still has the address the delivery was made for.</summary>
    public bool IsFor(RepositoryLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return link.Id == RepositoryLinkId && link.Url == RepositoryUrl;
    }

    /// <summary>
    /// A worker begins the current attempt. It fails when the attempt was already begun: a redelivered message then calls
    /// <see cref="Interrupt"/> first.
    /// </summary>
    // DECISION (ADR 0164): no event for StartAttempt and RecordCommit; neither the status nor the failure code changes.
    public Result StartAttempt(DateTimeOffset now)
    {
        if (!IsOpen || AttemptStartedAt is not null)
        {
            return Result.Failure(AgentErrors.DeliveryInvalidTransition);
        }

        AttemptStartedAt = now;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>
    /// The current attempt is lost (the worker died, or its message never arrived). The next one begins, to be sent as a new
    /// message; after <see cref="MaxAutomaticAttempts"/> in a row the delivery stops with <see cref="AgentDeliveryFailure.Interrupted"/>:
    /// Failed from Pending, still Pushed when the commit is on the remote.
    /// </summary>
    // DECISION (ADR 0164): an attempt whose message was lost counts too. Sending the same one again without an end would keep the
    // hand-over of the task refused for as long as the broker is down.
    public Result Interrupt(DateTimeOffset now)
    {
        if (!IsOpen)
        {
            return Result.Failure(AgentErrors.DeliveryInvalidTransition);
        }

        if (AutomaticAttempts >= MaxAutomaticAttempts)
        {
            return Change(
                Status == AgentDeliveryStatus.Pushed ? AgentDeliveryStatus.Pushed : AgentDeliveryStatus.Failed,
                AgentDeliveryFailure.Interrupted,
                now);
        }

        Attempt++;
        AutomaticAttempts++;
        AttemptStartedAt = null;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>
    /// Saves the id of the commit before it is pushed (C4), so an attempt after a crash knows its own commit at the remote head.
    /// A later attempt may replace it while nothing has been pushed.
    /// </summary>
    public Result RecordCommit(CommitSha commit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(commit);
        if (!IsOpen || Status != AgentDeliveryStatus.Pending)
        {
            return Result.Failure(AgentErrors.DeliveryInvalidTransition);
        }

        CommitSha = commit;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>The saved commit is at the remote head: Pending to Pushed.</summary>
    public Result MarkPushed(DateTimeOffset now)
    {
        if (!IsOpen || Status != AgentDeliveryStatus.Pending)
        {
            return Result.Failure(AgentErrors.DeliveryInvalidTransition);
        }

        if (CommitSha is null)
        {
            return Result.Failure(AgentErrors.DeliveryCommitRequired);
        }

        PushedAt = now;
        return Change(AgentDeliveryStatus.Pushed, null, now);
    }

    /// <summary>
    /// The pull request exists: Pushed to Delivered. Without one it is valid only for a host that has no adapter
    /// (<paramref name="hostSupportsPullRequests"/> false, G5).
    /// </summary>
    public Result MarkDelivered(PullRequestReference? pullRequest, bool hostSupportsPullRequests, DateTimeOffset now)
    {
        if (!IsOpen || Status != AgentDeliveryStatus.Pushed)
        {
            return Result.Failure(AgentErrors.DeliveryInvalidTransition);
        }

        if (pullRequest is null == hostSupportsPullRequests)
        {
            return Result.Failure(AgentErrors.DeliveryPullRequestRequired);
        }

        PullRequestNumber = pullRequest?.Number;
        PullRequestUrl = pullRequest?.Url;
        return Change(AgentDeliveryStatus.Delivered, null, now);
    }

    /// <summary>The branch moved (<see cref="AgentDeliveryFailure.BranchMoved"/>). Final: a retry would find the same.</summary>
    public Result MarkConflict(DateTimeOffset now) =>
        IsOpen
            ? Change(AgentDeliveryStatus.Conflict, AgentDeliveryFailure.BranchMoved, now)
            : Result.Failure(AgentErrors.DeliveryInvalidTransition);

    /// <summary>Ends the delivery as Failed. The conflict and the pull request codes have their own methods.</summary>
    public Result Fail(AgentDeliveryFailure failure, DateTimeOffset now) =>
        !IsOpen ? Result.Failure(AgentErrors.DeliveryInvalidTransition)
        : !AgentDeliveryFailures.EndsAsFailed(failure) ? Result.Failure(AgentErrors.DeliveryFailureInvalid)
        : Change(AgentDeliveryStatus.Failed, failure, now);

    /// <summary>The commit is on the remote but the pull request failed: stays Pushed, with the code (G5).</summary>
    public Result FailPullRequest(AgentDeliveryFailure failure, DateTimeOffset now) =>
        !IsOpen || Status != AgentDeliveryStatus.Pushed ? Result.Failure(AgentErrors.DeliveryInvalidTransition)
        : !AgentDeliveryFailures.KeepsPushed(failure) ? Result.Failure(AgentErrors.DeliveryFailureInvalid)
        : Change(AgentDeliveryStatus.Pushed, failure, now);

    /// <summary>
    /// A person asks for another attempt (C9): back to Pushed when the commit is on the remote, otherwise to Pending. The attempt
    /// goes on counting and the automatic count starts again.
    /// </summary>
    public Result Retry(DateTimeOffset now, TimeSpan staleAfter)
    {
        if (!CanBeRetried(now, staleAfter))
        {
            return Result.Failure(AgentErrors.DeliveryNotRetryable);
        }

        Attempt++;
        AutomaticAttempts = 1;
        AttemptStartedAt = null;
        return Change(PushedAt is null ? AgentDeliveryStatus.Pending : AgentDeliveryStatus.Pushed, null, now);
    }

    /// <summary>True when an open delivery has not changed for longer than <paramref name="staleAfter"/>: its message or worker is gone.</summary>
    public bool IsStale(DateTimeOffset now, TimeSpan staleAfter) => IsOpen && now - UpdatedAt > staleAfter;

    /// <summary>True while a new run of the task must wait (C6): open and not stale.</summary>
    public bool IsInProgress(DateTimeOffset now, TimeSpan staleAfter) => IsOpen && !IsStale(now, staleAfter);

    /// <summary>Failed, Pushed with a failure code, or open but stale (C9).</summary>
    public bool CanBeRetried(DateTimeOffset now, TimeSpan staleAfter) =>
        Status == AgentDeliveryStatus.Failed
        || (Status == AgentDeliveryStatus.Pushed && FailureCode is not null)
        || IsStale(now, staleAfter);

    private Result Change(AgentDeliveryStatus to, AgentDeliveryFailure? failure, DateTimeOffset now)
    {
        var from = Status;
        Status = to;
        FailureCode = failure;
        UpdatedAt = now;
        RaiseChanged(from, now);
        return Result.Success();
    }

    private void RaiseChanged(AgentDeliveryStatus? from, DateTimeOffset now) => Raise(new AgentDeliveryStatusChanged(
        Id, AgentRunId, TaskItemId, ProjectId, from, Status, FailureCode, Attempt, now));
}
