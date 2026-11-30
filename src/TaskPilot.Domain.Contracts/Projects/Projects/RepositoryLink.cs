using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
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

    private RepositoryLink(RepositoryUrl url, BranchName defaultBranch, EncryptedSecret? credential)
        : base(RepositoryLinkId.New())
    {
        Url = url;
        DefaultBranch = defaultBranch;
        Credential = credential;
    }

    public RepositoryUrl Url { get; private set; }

    public BranchName DefaultBranch { get; private set; }

    public EncryptedSecret? Credential { get; private set; }

    public SyncStatus SyncStatus { get; private set; }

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

    internal static RepositoryLink Create(RepositoryUrl url, BranchName defaultBranch, EncryptedSecret? credential) =>
        new(url, defaultBranch, credential);

    internal bool Update(RepositoryUrl url, BranchName defaultBranch, RepositoryCredentialUpdate credentialUpdate)
    {
        var credential = credentialUpdate.ApplyTo(Credential);
        var urlChanged = url != Url;
        var branchChanged = defaultBranch != DefaultBranch;
        var changed = urlChanged || branchChanged || credential != Credential;

        // DECISION (3.5b, ADR 0103): a different URL is a different repository (its clone is recreated, C12), so everything the
        // last sync reported is dropped. A new default branch keeps the snapshot and LastSyncedAt but drops HeadCommit, which was
        // the head of the old branch. A credential change keeps everything: the repository did not change.
        if (urlChanged)
        {
            SyncStatus = SyncStatus.NeverSynced;
            LastSyncedAt = null;
            LastSyncError = null;
            HeadCommit = null;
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
        return changed;
    }

    internal void MarkSyncQueued()
    {
        SyncStatus = SyncStatus.Queued;
        LastSyncError = null;
    }

    // Allowed from every state: a redelivery finds Syncing, a duplicate delivery finds a final state, and syncing again is safe.
    internal void MarkSyncStarted()
    {
        SyncStatus = SyncStatus.Syncing;
        LastSyncError = null;
    }

    internal SyncTransition RecordSyncSucceeded(
        CommitSha headCommit, long sizeBytes, IReadOnlyCollection<RepositoryBranch> branches, DateTimeOffset now)
    {
        if (SyncStatus != SyncStatus.Syncing)
        {
            return SyncTransition.Stale;
        }

        SyncStatus = SyncStatus.Succeeded;
        LastSyncedAt = now;
        LastSyncError = null;
        HeadCommit = headCommit;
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
