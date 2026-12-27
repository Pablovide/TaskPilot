using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Projects.Projects;

public sealed class RepositoryLink : Entity<RepositoryLinkId>
{
    public const int LastSyncErrorMaxLength = 500;

    /// <summary>Most branches kept in the snapshot (3.5b C7).</summary>
    public const int MaxBranches = 500;

    private readonly List<RepositoryBranch> _branches = [];

    private RepositoryLink()
    {
        Url = null!;
        DefaultBranch = null!;
    }

    private RepositoryLink(RepositoryUrl url, BranchName defaultBranch, EncryptedSecret? credential, bool allowAgentPush)
        : base(RepositoryLinkId.New())
    {
        Url = url;
        DefaultBranch = defaultBranch;
        Credential = credential;
        AllowAgentPush = allowAgentPush;
    }

    public RepositoryUrl Url { get; private set; }

    public BranchName DefaultBranch { get; private set; }

    /// <summary>
    /// The branch that HEAD of the remote named at the last successful sync (SA-2, ADR 0168). <see cref="DefaultBranch"/> is what a
    /// person typed and can be another one. Null when the remote did not say it, and until the first sync that reads it.
    /// </summary>
    public BranchName? RemoteDefaultBranch { get; private set; }

    public EncryptedSecret? Credential { get; private set; }

    /// <summary>
    /// True when agents may push to this repository (ADR 0164). Never true without a credential; off by default, after a change of
    /// the URL and after the credential is gone.
    /// </summary>
    public bool AllowAgentPush { get; private set; }

    public SyncStatus SyncStatus { get; private set; }

    /// <summary>
    /// When the current <c>Queued</c> or <c>Syncing</c> state began (each queue request and each sync attempt restarts it); null
    /// in every other state. Used to tell a stranded sync from a running one (<see cref="IsSyncStale"/>).
    /// </summary>
    public DateTimeOffset? SyncStateChangedAt { get; private set; }

    /// <summary>Time of the last successful sync; null while no sync of the current URL has succeeded.</summary>
    public DateTimeOffset? LastSyncedAt { get; private set; }

    /// <summary>One of the <see cref="RepositorySyncFailures"/> messages while <see cref="SyncStatus"/> is Failed, else null.</summary>
    public string? LastSyncError { get; private set; }

    /// <summary>Head of <see cref="DefaultBranch"/> at the last successful sync.</summary>
    public CommitSha? HeadCommit { get; private set; }

    public long? RepositorySizeBytes { get; private set; }

    /// <summary>Remote branches at the last successful sync, in no guaranteed order once reloaded.</summary>
    public IReadOnlyList<RepositoryBranch> Branches => _branches.AsReadOnly();

    /// <summary>True when a clone and a branch snapshot of this URL exist; a later failed sync keeps them (C7).</summary>
    public bool HasSuccessfulSync => LastSyncedAt is not null;

    /// <summary>True for the default branch of the link and for the one of the remote itself: agents push to neither.</summary>
    public bool IsDefaultBranch(BranchName branch)
    {
        ArgumentNullException.ThrowIfNull(branch);
        return branch == DefaultBranch || branch == RemoteDefaultBranch;
    }

    /// <summary>
    /// True when the link has been <c>Queued</c> or <c>Syncing</c> for longer than <paramref name="staleAfter"/>: its message
    /// was lost or its worker died, so a sync may be requested again.
    /// </summary>
    // DECISION (3.5b review 1 R1-02, ADR 0103): a pending state without a start time (a row from before the column) is stale.
    public bool IsSyncStale(DateTimeOffset now, TimeSpan staleAfter) =>
        SyncStatus is SyncStatus.Queued or SyncStatus.Syncing
        && (SyncStateChangedAt is not { } since || now - since > staleAfter);

    internal static Result<RepositoryLink> Create(
        RepositoryUrl url, BranchName defaultBranch, EncryptedSecret? credential, bool allowAgentPush) =>
        allowAgentPush && credential is null
            ? Result.Failure<RepositoryLink>(ProjectErrors.AgentPushNeedsCredential)
            : Result.Success(new RepositoryLink(url, defaultBranch, credential, allowAgentPush));

    /// <summary>Applies the update, or changes nothing when agent push is refused. The value is true when a sync is needed.</summary>
    internal Result<bool> Update(
        RepositoryUrl url, BranchName defaultBranch, RepositoryCredentialUpdate credentialUpdate, bool? allowAgentPush)
    {
        // DECISION (3.5b review 1 R1-03, narrows G3, ADR 0103): a stored token never follows the link to another authority
        // (host or port): whoever may edit the link cannot read the token, so must not be able to choose where it is sent.
        // Keep then means Clear. A change of path only keeps it.
        var credential = credentialUpdate == RepositoryCredentialUpdate.Keep && !url.HasSameAuthority(Url)
            ? null
            : credentialUpdate.ApplyTo(Credential);
        var urlChanged = url != Url;
        var branchChanged = defaultBranch != DefaultBranch;
        var changed = urlChanged || branchChanged || credential != Credential;

        // DECISION (ADR 0164, G2): permission to write is given to one repository. Another URL turns it off even when this request
        // asks for true: the client may only repeat what it read, so allowing the new repository is a request of its own.
        // Without a credential a switch that was on goes off with it; asking to turn it on is refused.
        if (allowAgentPush == true && !AllowAgentPush && !urlChanged && credential is null)
        {
            return Result.Failure<bool>(ProjectErrors.AgentPushNeedsCredential);
        }

        AllowAgentPush = !urlChanged && credential is not null && (allowAgentPush ?? AllowAgentPush);

        // DECISION (3.5b, ADR 0103): a different URL is a different repository (its clone is recreated, C12), so everything the
        // last sync reported is dropped. A new default branch keeps the snapshot and LastSyncedAt but drops HeadCommit, which was
        // the head of the old branch. A credential change keeps everything: the repository did not change.
        if (urlChanged)
        {
            SyncStatus = SyncStatus.NeverSynced;
            SyncStateChangedAt = null;
            LastSyncedAt = null;
            LastSyncError = null;
            HeadCommit = null;
            RemoteDefaultBranch = null;
            RepositorySizeBytes = null;
            _branches.Clear();
        }
        else if (branchChanged)
        {
            HeadCommit = null;
        }

        Url = url;
        DefaultBranch = defaultBranch;
        Credential = credential;
        return Result.Success(changed);
    }

    internal void MarkSyncQueued(DateTimeOffset now)
    {
        SyncStatus = SyncStatus.Queued;
        SyncStateChangedAt = now;
        LastSyncError = null;
    }

    // Allowed from every state: a redelivery finds Syncing, a duplicate delivery finds a final state, and syncing again is safe.
    // So a new message also takes over a stale Syncing link (and a fresh one: after a crash the redelivery resumes at once).
    internal void MarkSyncStarted(DateTimeOffset now)
    {
        SyncStatus = SyncStatus.Syncing;
        SyncStateChangedAt = now;
        LastSyncError = null;
    }

    internal SyncTransition RecordSyncSucceeded(
        CommitSha headCommit,
        long sizeBytes,
        IReadOnlyCollection<RepositoryBranch> branches,
        DateTimeOffset now,
        BranchName? remoteDefaultBranch)
    {
        if (SyncStatus != SyncStatus.Syncing)
        {
            return SyncTransition.Stale;
        }

        SyncStatus = SyncStatus.Succeeded;
        SyncStateChangedAt = null;
        LastSyncedAt = now;
        LastSyncError = null;
        HeadCommit = headCommit;
        RemoteDefaultBranch = remoteDefaultBranch;
        RepositorySizeBytes = sizeBytes;
        ReplaceBranches(branches);
        return SyncTransition.Applied;
    }

    internal SyncTransition RecordSyncFailed(RepositorySyncFailure reason)
    {
        var message = RepositorySyncFailures.MessageFor(reason);
        if (SyncStatus != SyncStatus.Syncing)
        {
            return SyncTransition.Stale;
        }

        // The head, size, snapshot and LastSyncedAt of the last success stay (C7).
        SyncStatus = SyncStatus.Failed;
        SyncStateChangedAt = null;
        LastSyncError = message;
        return SyncTransition.Applied;
    }

    // DECISION (3.5b C7, ADR 0103): one entry per name (git names are case-sensitive), newest commit first, capped at MaxBranches.
    // The default branch is always kept, even when it is older than the cap, because the branch list must contain it.
    private void ReplaceBranches(IReadOnlyCollection<RepositoryBranch> branches)
    {
        var snapshot = branches
            .DistinctBy(b => b.Name)
            .OrderByDescending(b => b.Name == DefaultBranch)
            .ThenByDescending(b => b.LastCommitAt)
            .ThenBy(b => b.Name.Value, StringComparer.Ordinal)
            .Take(MaxBranches)
            .OrderByDescending(b => b.LastCommitAt)
            .ThenBy(b => b.Name.Value, StringComparer.Ordinal)
            // An unchanged branch keeps its instance, so persistence sees no change for it.
            .Select(b => _branches.Find(existing => existing == b) ?? b)
            .ToList();

        _branches.Clear();
        _branches.AddRange(snapshot);
    }
}
