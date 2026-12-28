using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The only port that writes to a remote repository (G4, ADR 0164), registered in the Worker only. It can do one thing: put one
/// commit on one branch that is not the default branch. It never deletes, forces, merges or tags. A business failure is a failed
/// result made by <see cref="AgentDeliveryFailures.ToError"/>; infrastructure problems and cancellation by the caller throw.
/// </summary>
public interface IRepositoryWriter
{
    /// <summary>
    /// Reads the head of the target's branch on the remote. A delivery that already saved a commit id asks this first (C15): the same
    /// id at the head means that an earlier attempt pushed it, even when the base commit is no longer in a clone.
    /// </summary>
    Task<Result<RepositoryBranchHead>> ReadHeadAsync(RepositoryPushTarget target, CancellationToken cancellationToken);

    /// <summary>
    /// Builds the commit, hands its id to <paramref name="saveCommit"/> and then pushes it. Succeeds with the id when the commit is at
    /// the remote head, also when it already was. A branch at any other commit than the base is
    /// <see cref="AgentDeliveryFailure.BranchMoved"/> and nothing is pushed.
    /// </summary>
    /// <param name="request">The commit and its target.</param>
    /// <param name="saveCommit">
    /// Must store the id before it returns (C4). Awaited once, after the commit exists and directly before the first request, while the
    /// writer holds the lock of the link. The wait for that lock may be long, so this is the place to check again that the push is
    /// still allowed (SA-3). It may throw: then nothing is sent, not even a question, and the exception reaches the caller unchanged.
    /// It must not start or await a sync, a delete or another push of the same link, which wait for the same lock.
    /// </param>
    /// <param name="cancellationToken">Cancels the whole operation.</param>
    Task<Result<CommitSha>> PushAsync(
        RepositoryPushRequest request,
        Func<CommitSha, CancellationToken, Task> saveCommit,
        CancellationToken cancellationToken);
}
