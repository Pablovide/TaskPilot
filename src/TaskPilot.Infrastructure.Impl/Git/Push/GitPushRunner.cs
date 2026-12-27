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

/// <summary>Runs one push of one commit to one branch through <see cref="PinnedPushSubtransport"/>.</summary>
internal static class GitPushRunner
{
    public static async Task<GitPushResult> PushAsync(
        PushWorkspace workspace, GitPushSession session, CredentialsHandler credentials)
    {
        Exception? error = null;
        GitPushOutcome? decided = null;
        string? remoteHead = null;
        string? refusal = null;
        var token = session.CancellationToken;
        var target = session.Target;

        var options = new PushOptions
        {
            CredentialsProvider = credentials,
            OnPackBuilderProgress = (_, _, _) => !token.IsCancellationRequested,
            OnPushTransferProgress = (_, _, _) => !token.IsCancellationRequested,
            // The decision of G4, on the same advertisement whose ids go into the command. False stops before a pack is built.
            OnNegotiationCompletedBeforePush = updates =>
            {
                var old = updates.Single().SourceObjectId;
                remoteHead = old == ObjectId.Zero ? null : old.Sha;
                decided = remoteHead is null || remoteHead == target.BaseCommit ? null
                    : remoteHead == target.NewCommit ? GitPushOutcome.AlreadyPushed
                    : GitPushOutcome.Conflict;
                return decided is null;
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
                        workspace.Repository.Network.Remotes[PushWorkspace.RemoteName],
                        target.NewCommit,
                        target.Reference,
                        options);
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

        return decided is { } outcome ? new GitPushResult(outcome, remoteHead)
            : refusal is not null ? new GitPushResult(GitPushOutcome.Refused, remoteHead, Refusal: refusal)
            : error is null ? new GitPushResult(GitPushOutcome.Pushed, remoteHead)
            : new GitPushResult(
                GitPushOutcome.Failed,
                remoteHead,
                session.Failure ?? (token.IsCancellationRequested ? GitPushFailure.TimedOut : GitPushFailure.NetworkError),
                error.Message);
    }
}
