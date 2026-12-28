using LibGit2Sharp;
using LibGit2Sharp.Handlers;

namespace TaskPilot.Infrastructure.Git.Push;

internal enum GitPushOutcome
{
    Pushed,

    /// <summary>The branch was at the new commit already; nothing was sent.</summary>
    AlreadyPushed,

    /// <summary>The branch is at a commit that is neither the base nor the new one; nothing was sent.</summary>
    Conflict,

    /// <summary>The server took the request and refused the ref: a lost race or a rule of the server.</summary>
    Refused,

    Failed,
}

/// <param name="RemoteHead">The branch in the advertisement of this push; null when it was missing or never read.</param>
/// <param name="Refusal">What the server said about a refused ref, or the text of the error. May be remote text: for the Debug log only.</param>
internal sealed record GitPushResult(GitPushOutcome Outcome, string? RemoteHead, GitPushFailure? Failure = null, string? Refusal = null);

/// <summary>Runs one exchange about one branch through <see cref="PinnedPushSubtransport"/>.</summary>
internal static class GitPushRunner
{
    // libgit2's own categories of an error that came from what the remote sent (GIT_ERROR_NET, GIT_ERROR_SSL, GIT_ERROR_HTTP).
    private static readonly int[] RemoteCategories = [12, 16, 34];

    /// <summary>Pushes <see cref="GitPushTarget.NewCommit"/> when the branch is missing or at the base commit.</summary>
    public static async Task<GitPushResult> PushAsync(
        PushWorkspace workspace, GitPushSession session, CredentialsHandler credentials)
    {
        var target = session.Target;
        GitPushOutcome? decided = null;
        string? remoteHead = null;

        // The decision of G4, on the same advertisement whose ids go into the command. False stops before a pack is built.
        var (error, refusal) = await RunAsync(workspace, session, credentials, target.NewCommit, head =>
        {
            remoteHead = head;
            decided = head is null || head == target.BaseCommit ? null
                : head == target.NewCommit ? GitPushOutcome.AlreadyPushed
                : GitPushOutcome.Conflict;
            return decided is null;
        });

        return decided is { } outcome ? new GitPushResult(outcome, remoteHead)
            : refusal is not null ? new GitPushResult(GitPushOutcome.Refused, remoteHead, Refusal: refusal)
            : error is null ? new GitPushResult(GitPushOutcome.Pushed, remoteHead)
            : new GitPushResult(GitPushOutcome.Failed, remoteHead, Classify(session, error), error.Message);
    }

    /// <summary>
    /// Reads the head of the session's branch from a receive-pack advertisement and sends nothing: the session allows no command
    /// (<see cref="GitPushTarget.MissingId"/>), and the exchange stops at the advertisement.
    /// </summary>
    /// <param name="localCommit">Any commit of the workspace: libgit2 wants a source for the update it is asked about.</param>
    public static async Task<(string? Head, GitPushFailure? Failure)> ReadHeadAsync(
        PushWorkspace workspace, GitPushSession session, CredentialsHandler credentials, string localCommit)
    {
        var read = false;
        string? head = null;
        var (error, _) = await RunAsync(workspace, session, credentials, localCommit, found =>
        {
            read = true;
            head = found;
            return false;
        });

        return read ? (head, null) : (null, error is null ? GitPushFailure.Local : Classify(session, error));
    }

    private static async Task<(Exception? Error, string? Refusal)> RunAsync(
        PushWorkspace workspace, GitPushSession session, CredentialsHandler credentials, string source, Func<string?, bool> goesOn)
    {
        Exception? error = null;
        string? refusal = null;
        var token = session.CancellationToken;
        var options = new PushOptions
        {
            CredentialsProvider = credentials,
            OnPackBuilderProgress = (_, _, _) => !token.IsCancellationRequested,
            OnPushTransferProgress = (_, _, _) => !token.IsCancellationRequested,
            // SourceObjectId is the OLD id of the remote branch, against what its name says (spike report, answer 3).
            OnNegotiationCompletedBeforePush = updates =>
            {
                var old = updates.Single().SourceObjectId;
                return goesOn(old == ObjectId.Zero ? null : old.Sha);
            },
            // The only sign of a refused ref: Push returns normally after it.
            OnPushStatusError = status => refusal = status.Message ?? string.Empty,
        };

        // libgit2 blocks, so it gets a thread of its own, which also holds the session the transport looks up.
        await Task.Factory.StartNew(
            () =>
            {
                GitPushSession.Current = session;
                try
                {
                    token.ThrowIfCancellationRequested();
                    workspace.Repository.Network.Push(
                        workspace.Repository.Network.Remotes[PushWorkspace.RemoteName], source, session.Target.Reference, options);
                }
                catch (Exception exception)
                {
                    error = exception;
                }
                finally
                {
                    GitPushSession.Current = null;
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        return (error, refusal);
    }

    private static GitPushFailure Classify(GitPushSession session, Exception error) =>
        session.Failure
        ?? (session.CancellationToken.IsCancellationRequested ? GitPushFailure.TimedOut
            : session.Answered
                || (error is LibGit2SharpException && error.Data["libgit2.category"] is int category && RemoteCategories.Contains(category))
                ? GitPushFailure.NetworkError
                : GitPushFailure.Local);
}
