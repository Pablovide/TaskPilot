using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using LibGit2Sharp;
using Microsoft.Extensions.Logging;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;

namespace TaskPilot.Infrastructure.Git;

/// <summary>
/// The Worker's read-only clones (3.5b G5, ADR 0107), one bare repository per link under
/// <c>&lt;ClonesRoot&gt;/&lt;projectId&gt;/&lt;linkId&gt;</c>. Nothing is checked out, nothing from a repository runs and
/// this store sends nothing to a remote: <see cref="RepositoryWriter"/> pushes from a folder of its own, while it holds the link
/// (<see cref="HoldAsync"/>). One operation per link at a time inside this process; two Worker instances on one volume are not
/// supported.
/// </summary>
internal sealed partial class RepositoryCloneStore(
    IOptions<GitOptions> options,
    ISecretProtector secretProtector,
    IGitHostConnections connections,
    ILogger<RepositoryCloneStore> logger) : IRepositoryCloneStore, IRepositoryCloneLocator
{
    private const string StagingSuffix = ".new";
    private const string RetiredSuffix = ".drop";
    private const string PreviousSuffix = ".old";
    private const string PushSuffix = ".push";
    private const string RemoteName = "origin";
    private const string RemoteBranchPrefix = "refs/remotes/origin/";

    private readonly ConcurrentDictionary<RepositoryLinkId, SemaphoreSlim> locks = new();
    private readonly GitOptions settings = options.Value;

    public bool TryGetClonePath(ProjectId projectId, RepositoryLinkId linkId, [MaybeNullWhen(false)] out string path) =>
        TryGetValid(PathOf(projectId, linkId), out path);

    public bool TryGetPreviousClonePath(ProjectId projectId, RepositoryLinkId linkId, [MaybeNullWhen(false)] out string path) =>
        TryGetValid(PathOf(projectId, linkId) + PreviousSuffix, out path);

    /// <summary>
    /// Waits for the running operation of a link and keeps the next one out until the result is disposed (C13), so no sync
    /// moves the clone under a push that borrows its objects.
    /// </summary>
    public async Task<IDisposable> HoldAsync(RepositoryLinkId linkId, CancellationToken cancellationToken)
    {
        var gate = GateFor(linkId);
        await gate.WaitAsync(cancellationToken);
        return new Hold(gate);
    }

    /// <summary>
    /// An empty place for the workspace of one push; only for the holder of the link. It has one name per link, so what a crash
    /// left there goes with the next push, sync or delete of the link.
    /// </summary>
    public string PreparePushPath(ProjectId projectId, RepositoryLinkId linkId)
    {
        var path = PathOf(projectId, linkId) + PushSuffix;
        CloneDirectory.Delete(path);
        Directory.CreateDirectory(ProjectPath(projectId));
        return path;
    }

    private static bool TryGetValid(string candidate, [MaybeNullWhen(false)] out string path)
    {
        // The reader of the clone gets the same process settings as the writer, before libgit2 opens anything.
        GitRuntime.Initialize();
        path = Directory.Exists(candidate) && Repository.IsValid(candidate) ? candidate : null;
        return path is not null;
    }

    public Task<Result<RepositorySyncOutcome>> SyncAsync(RepositorySyncTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        // AbsoluteUri, not ToString(): the escaped form is the one to connect to.
        return SyncFromAsync(target, target.Url.Value.AbsoluteUri, cancellationToken);
    }

    /// <summary>
    /// Test seam (G12): <paramref name="remote"/> may be the path of a local repository. Never reachable from a request: the
    /// only production caller is <see cref="SyncAsync"/>, which passes the https address of the link.
    /// </summary>
    internal async Task<Result<RepositorySyncOutcome>> SyncFromAsync(
        RepositorySyncTarget target, string remote, CancellationToken cancellationToken)
    {
        var gate = GateFor(target.RepositoryLinkId);
        await gate.WaitAsync(cancellationToken);
        try
        {
            var result = await ReplaceCloneAsync(target, remote, cancellationToken);
            if (result.IsSuccess)
            {
                DeleteSiblings(target.ProjectId, target.RepositoryLinkId);
            }

            return result;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task DeleteAsync(ProjectId projectId, RepositoryLinkId repositoryLinkId, CancellationToken cancellationToken)
    {
        var gate = GateFor(repositoryLinkId);
        await gate.WaitAsync(cancellationToken);
        try
        {
            var path = PathOf(projectId, repositoryLinkId);
            CloneDirectory.Delete(path + StagingSuffix);
            CloneDirectory.Delete(path + RetiredSuffix);
            CloneDirectory.Delete(path + PreviousSuffix);
            CloneDirectory.Delete(path + PushSuffix);
            CloneDirectory.Delete(path);

            var project = new DirectoryInfo(ProjectPath(projectId));
            if (project.Exists && !project.EnumerateFileSystemInfos().Any())
            {
                project.Delete();
            }
        }
        finally
        {
            gate.Release();
        }
    }

    // DECISION (WS2, DECISION per host, ADR 0108): the user name each host documents for token authentication over https.
    internal static string UsernameFor(string host) => host.ToUpperInvariant() switch
    {
        "GITLAB.COM" => "oauth2",
        "BITBUCKET.ORG" => "x-token-auth",
        _ => "x-access-token",
    };

    // DECISION (WS2, C3, ADR 0107): every sync makes a fresh depth-1 clone beside the current one and swaps it in. In 0.32.0
    // only Repository.Clone produces a shallow repository (init and fetch with a depth download the whole history), and a
    // shallow fetch into an existing clone cannot be tested without a live server (the local transport has no shallow
    // support). So a clone never grows with old history, never mixes two remotes (C12) and never inherits a stale lock file,
    // and a failed sync leaves the clone of the last success untouched. Cost: each sync downloads the branch tips again.
    // DECISION (done-sync review 2 R2-01, ADR 0160): the replaced clone stays as the previous one, because a depth-1 clone of a moved
    // branch no longer has the commit a running pipeline is based on. A sync that moved no branch does not push it out.
    private async Task<Result<RepositorySyncOutcome>> ReplaceCloneAsync(
        RepositorySyncTarget target, string remote, CancellationToken cancellationToken)
    {
        GitRuntime.Initialize();
        var path = PathOf(target.ProjectId, target.RepositoryLinkId);
        var staging = path + StagingSuffix;
        CloneDirectory.Delete(staging);
        CloneDirectory.Delete(path + RetiredSuffix);
        CloneDirectory.Delete(path + PushSuffix);

        // A clone of another address is not "the last success of this link": it goes before anything is fetched (C12).
        if (Directory.Exists(path) && !IsCloneOf(path, remote))
        {
            CloneDirectory.Delete(path);
            CloneDirectory.Delete(path + PreviousSuffix);
        }

        Directory.CreateDirectory(ProjectPath(target.ProjectId));
        try
        {
            var (failure, remoteDefault) = await CloneAsync(target, remote, staging, cancellationToken);
            if (failure is { } reason)
            {
                return Fail(target, reason);
            }

            var size = CloneDirectory.Measure(staging);
            if (size > settings.MaxRepositorySizeBytes)
            {
                return Fail(target, RepositorySyncFailure.RepositoryTooLarge);
            }

            if (ReadSnapshot(staging, target.DefaultBranch) is not { } snapshot)
            {
                return Fail(target, RepositorySyncFailure.DefaultBranchNotFound);
            }

            var replaced = Directory.Exists(path);
            var moved = replaced && !ReadTips(path).SetEquals(ReadTips(staging));
            if (replaced)
            {
                Directory.Move(path, path + RetiredSuffix);
            }

            Directory.Move(staging, path);
            if (moved)
            {
                CloneDirectory.Delete(path + PreviousSuffix);
                Directory.Move(path + RetiredSuffix, path + PreviousSuffix);
            }

            CloneDirectory.Delete(path + RetiredSuffix);
            return Result.Success(new RepositorySyncOutcome(snapshot.Head, size, snapshot.Branches)
            {
                RemoteDefaultBranch = remoteDefault,
            });
        }
        finally
        {
            CloneDirectory.Delete(staging);
        }
    }

    private Result<RepositorySyncOutcome> Fail(RepositorySyncTarget target, RepositorySyncFailure reason)
    {
        // A repository over the limit may not stay on disk at all (G5), not even as the clone of an earlier, smaller state.
        if (reason == RepositorySyncFailure.RepositoryTooLarge)
        {
            var path = PathOf(target.ProjectId, target.RepositoryLinkId);
            CloneDirectory.Delete(path);
            CloneDirectory.Delete(path + PreviousSuffix);
        }

        return Result.Failure<RepositorySyncOutcome>(RepositorySyncFailures.ToError(reason));
    }

    /// <summary>
    /// Clones into <paramref name="destination"/>; no failure on success. Infrastructure problems throw. The default branch is what the
    /// remote's advertisement says, because the clone's own HEAD may be a guess of libgit2 (SA-2); a local clone has none.
    /// </summary>
    private async Task<(RepositorySyncFailure? Failure, BranchName? RemoteDefault)> CloneAsync(
        RepositorySyncTarget target, string remote, string destination, CancellationToken cancellationToken)
    {
        // The timeout cancels the https requests themselves; the progress callbacks stop the work libgit2 does between them
        // (and the whole of a local clone, which has no requests).
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(settings.SyncTimeout);
        var token = timeout.Token;
        using var http = new HttpMessageInvoker(connections.CreateHandler(), disposeHandler: true);
        var session = new GitFetchSession(http, settings.MaxRepositorySizeBytes, token);

        var fetch = new FetchOptions
        {
            Depth = remote.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? 1 : 0,
            TagFetchMode = TagFetchMode.None,
            OnProgress = _ => !token.IsCancellationRequested,
            OnTransferProgress = progress => !token.IsCancellationRequested && session.CheckSize(progress.ReceivedBytes),
            CredentialsProvider = (_, _, _) => Credentials(target, session),
        };

        Exception? error = null;
        // libgit2 blocks, so it gets a thread of its own, which also holds the session the transport looks up.
        await Task.Factory.StartNew(
            () =>
            {
                GitFetchSession.Current = session;
                try
                {
                    token.ThrowIfCancellationRequested();
                    Repository.Clone(remote, destination, new CloneOptions(fetch)
                    {
                        IsBare = true,
                        Checkout = false,
                        RecurseSubmodules = false,
                    });
                }
                catch (Exception exception)
                {
                    error = exception;
                }
                finally
                {
                    GitFetchSession.Current = null;
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        cancellationToken.ThrowIfCancellationRequested();

        var failure = session.Failure == RepositorySyncFailure.RepositoryTooLarge ? session.Failure
            : timeout.IsCancellationRequested ? RepositorySyncFailure.TimedOut
            : error is null ? null
            : session.Failure ?? Classify(error);

        if (failure is { } reason)
        {
            // Only the type of the exception: its text may repeat the address or what the server sent (G4).
            LogSyncFailed(reason, error?.GetType().Name ?? "none", target.ProjectId, target.RepositoryLinkId);
        }

        return (failure, GitAdvertisement.DefaultBranch(session.Advertisement));
    }

    // The statuses of an https remote are reported by the transport; this covers what libgit2 finds by itself.
    private static RepositorySyncFailure Classify(Exception error) => error switch
    {
        // A lock or a disk, not the remote: the consumer retries.
        LockedFileException => throw new IOException("The clone is locked.", error),
        RepositoryNotFoundException or NotFoundException => RepositorySyncFailure.RepositoryNotFound,
        LibGit2SharpException => RepositorySyncFailure.NetworkError,
        _ => throw new InvalidOperationException($"The clone failed ({error.GetType().Name}).", error),
    };

    // The one place where the stored token is unprotected (G3): when the remote has asked for it.
    private UsernamePasswordCredentials Credentials(RepositorySyncTarget target, GitFetchSession session)
    {
        if (target.Credential is { } stored && secretProtector.Unprotect(stored) is { IsSuccess: true } clear)
        {
            return new UsernamePasswordCredentials
            {
                Username = UsernameFor(target.Url.Value.IdnHost),
                Password = clear.Value,
            };
        }

        // No token, or one this installation can no longer decrypt (its key changed).
        session.Fail(RepositorySyncFailure.AuthenticationFailed);
        throw new InvalidOperationException(RepositorySyncFailures.AuthenticationFailed);
    }

    private static bool IsCloneOf(string path, string remote)
    {
        if (!Repository.IsValid(path))
        {
            return false;
        }

        using var repository = new Repository(path);
        return string.Equals(repository.Network.Remotes[RemoteName]?.Url, remote, StringComparison.Ordinal);
    }

    /// <summary>Every remote branch with the id it points to.</summary>
    private static HashSet<(string Name, string Target)> ReadTips(string path)
    {
        using var repository = new Repository(path);
        return repository.Refs.FromGlob(RemoteBranchPrefix + "*").Select(r => (r.CanonicalName, r.TargetIdentifier)).ToHashSet();
    }

    /// <summary>Strips what the clone has beyond the remote branches and reads them; null without the default branch.</summary>
    private static (CommitSha Head, IReadOnlyList<RepositoryBranch> Branches)? ReadSnapshot(string path, BranchName defaultBranch)
    {
        // No hooks: libgit2 never runs one, and the samples it creates are removed too.
        CloneDirectory.Delete(Path.Combine(path, "hooks"));

        using var repository = new Repository(path);
        // No tags (a clone without a depth fetches them whatever the options say).
        foreach (var tag in repository.Refs.FromGlob("refs/tags/*").ToList())
        {
            repository.Refs.Remove(tag);
        }

        CommitSha? head = null;
        var branches = new List<RepositoryBranch>();
        foreach (var reference in repository.Refs.FromGlob(RemoteBranchPrefix + "*"))
        {
            // origin/HEAD is symbolic and is not a branch; a name the domain refuses (or over 255 characters) is skipped.
            if (BranchName.Create(reference.CanonicalName[RemoteBranchPrefix.Length..]) is not { IsSuccess: true } name
                || ReadTip(reference) is not var (sha, committedAt))
            {
                continue;
            }

            branches.Add(new RepositoryBranch(name.Value, sha, committedAt));
            if (name.Value == defaultBranch)
            {
                head = sha;
            }
        }

        if (head is null)
        {
            return null;
        }

        // Newest first and capped (C7); the default branch is never the one cut off.
        var kept = branches
            .OrderByDescending(branch => branch.Name == defaultBranch)
            .ThenByDescending(branch => branch.LastCommitAt)
            .ThenBy(branch => branch.Name.Value, StringComparer.Ordinal)
            .Take(RepositoryLink.MaxBranches)
            .OrderByDescending(branch => branch.LastCommitAt)
            .ThenBy(branch => branch.Name.Value, StringComparer.Ordinal)
            .ToList();
        return (head, kept);
    }

    // DECISION (review 1 R1-01): whoever can push one branch controls its commit, so nothing in it may fail the sync of the
    // others. A tip libgit2 cannot read drops that branch only (without the default branch the sync then says so).
    private static (CommitSha Sha, DateTimeOffset CommittedAt)? ReadTip(Reference reference)
    {
        try
        {
            return reference is DirectReference { Target: Commit tip }
                ? (CommitSha.Create(tip.Sha).Value, CommitTime(tip))
                : null;
        }
        catch (LibGit2SharpException)
        {
            return null;
        }
    }

    // A committer date or time zone offset that .NET cannot represent becomes the Unix epoch: the branch sorts as the oldest.
    private static DateTimeOffset CommitTime(Commit tip)
    {
        try
        {
            return tip.Committer.When;
        }
        catch (ArgumentException)
        {
            return DateTimeOffset.UnixEpoch;
        }
    }

    // C12: covers a delete message that was lost. Only folders named after another link id are touched, and a busy one is left
    // alone. A cleanup that fails does not fail the sync that succeeded; the next one tries again.
    private void DeleteSiblings(ProjectId projectId, RepositoryLinkId current)
    {
        foreach (var directory in new DirectoryInfo(ProjectPath(projectId)).GetDirectories())
        {
            if (!Guid.TryParse(directory.Name.Split('.')[0], out var id) || id == current.Value)
            {
                continue;
            }

            var gate = GateFor(RepositoryLinkId.From(id));
            if (!gate.Wait(0))
            {
                continue;
            }

            try
            {
                CloneDirectory.Delete(directory.FullName);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                LogCleanupFailed(exception.GetType().Name, projectId, RepositoryLinkId.From(id));
            }
            finally
            {
                gate.Release();
            }
        }
    }

    private sealed class Hold(SemaphoreSlim gate) : IDisposable
    {
        private int released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) == 0)
            {
                gate.Release();
            }
        }
    }

    private SemaphoreSlim GateFor(RepositoryLinkId linkId) => locks.GetOrAdd(linkId, _ => new SemaphoreSlim(1, 1));

    // Both segments are formatted Guids: nothing a user typed is ever part of a path.
    private string ProjectPath(ProjectId projectId) => Path.Combine(settings.ClonesRoot, projectId.Value.ToString("D"));

    private string PathOf(ProjectId projectId, RepositoryLinkId linkId) =>
        Path.Combine(ProjectPath(projectId), linkId.Value.ToString("D"));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Repository sync failed: {Failure} ({ExceptionType}), project {ProjectId} link {LinkId}")]
    private partial void LogSyncFailed(RepositorySyncFailure failure, string exceptionType, ProjectId projectId, RepositoryLinkId linkId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete an old clone ({ExceptionType}), project {ProjectId} link {LinkId}")]
    private partial void LogCleanupFailed(string exceptionType, ProjectId projectId, RepositoryLinkId linkId);
}
