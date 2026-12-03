using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using static TaskPilot.Domain.Tests.Projects.Projects.ProjectBuilder;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class ProjectRepositorySyncTests
{
    private static readonly CommitSha Head = Sha('a');

    private static CommitSha Sha(char digit) => CommitSha.Create(new string(digit, CommitSha.Length)).Value;

    private static RepositoryBranch Remote(string name, int ageInDays = 0, char head = 'a') =>
        new(Branch(name), Sha(head), Now.AddDays(-ageInDays));

    private static (Project Project, RepositoryLinkId LinkId) Linked()
    {
        var project = WithLink();
        return (project, project.RepositoryLink!.Id);
    }

    private static (Project Project, RepositoryLinkId LinkId) Syncing()
    {
        var (project, linkId) = Linked();
        project.MarkSyncQueued(linkId, Now);
        project.MarkSyncStarted(linkId, Now);
        return (project, linkId);
    }

    private static (Project Project, RepositoryLinkId LinkId) Synced()
    {
        var (project, linkId) = Syncing();
        project.RecordSyncSucceeded(linkId, Head, 1024, [Remote("main"), Remote("develop", 1)], Now);
        return (project, linkId);
    }

    private static void ResyncSucceeds(Project project, RepositoryLinkId linkId, params RepositoryBranch[] branches)
    {
        project.MarkSyncQueued(linkId, Now);
        project.MarkSyncStarted(linkId, Now);
        Assert.Equal(SyncTransition.Applied, project.RecordSyncSucceeded(linkId, Head, 1, branches, Now));
    }

    [Fact]
    public void ANewLinkWasNeverSynced()
    {
        var link = Linked().Project.RepositoryLink!;

        Assert.Equal(SyncStatus.NeverSynced, link.SyncStatus);
        Assert.False(link.HasSuccessfulSync);
        Assert.Null(link.LastSyncedAt);
        Assert.Null(link.LastSyncError);
        Assert.Null(link.HeadCommit);
        Assert.Null(link.RepositorySizeBytes);
        Assert.Empty(link.Branches);
    }

    [Fact]
    public void QueueThenStartMovesThroughQueuedAndSyncing()
    {
        var (project, linkId) = Linked();

        Assert.Equal(SyncTransition.Applied, project.MarkSyncQueued(linkId, Now));
        Assert.Equal(SyncStatus.Queued, project.RepositoryLink!.SyncStatus);
        Assert.Equal(SyncTransition.Applied, project.MarkSyncStarted(linkId, Now));
        Assert.Equal(SyncStatus.Syncing, project.RepositoryLink.SyncStatus);
    }

    [Fact]
    public void SuccessStoresHeadSizeBranchesAndTime()
    {
        var link = Synced().Project.RepositoryLink!;

        Assert.Equal(SyncStatus.Succeeded, link.SyncStatus);
        Assert.True(link.HasSuccessfulSync);
        Assert.Equal(Now, link.LastSyncedAt);
        Assert.Equal(Head, link.HeadCommit);
        Assert.Equal(1024, link.RepositorySizeBytes);
        Assert.Equal(["main", "develop"], link.Branches.Select(b => b.Name.Value));
        Assert.Null(link.LastSyncError);
    }

    [Fact]
    public void FailureStoresTheFixedMessageAndKeepsTheLastSuccess()
    {
        var (project, linkId) = Synced();
        project.MarkSyncQueued(linkId, Now);
        project.MarkSyncStarted(linkId, Now);

        var transition = project.RecordSyncFailed(linkId, RepositorySyncFailure.AuthenticationFailed, Now.AddHours(1));

        var link = project.RepositoryLink!;
        Assert.Equal(SyncTransition.Applied, transition);
        Assert.Equal(SyncStatus.Failed, link.SyncStatus);
        Assert.Equal("Authentication failed.", link.LastSyncError);
        Assert.Equal(Now, link.LastSyncedAt);
        Assert.Equal(Head, link.HeadCommit);
        Assert.Equal(1024, link.RepositorySizeBytes);
        Assert.Equal(2, link.Branches.Count);
    }

    [Fact]
    public void FirstFailureLeavesNoSuccessfulSync()
    {
        var (project, linkId) = Syncing();

        project.RecordSyncFailed(linkId, RepositorySyncFailure.HostNotAllowed, Now);

        Assert.False(project.RepositoryLink!.HasSuccessfulSync);
        Assert.Empty(project.RepositoryLink.Branches);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void QueueingOrStartingClearsThePreviousError(bool start)
    {
        var (project, linkId) = Syncing();
        project.RecordSyncFailed(linkId, RepositorySyncFailure.NetworkError, Now);

        _ = start ? project.MarkSyncStarted(linkId, Now) : project.MarkSyncQueued(linkId, Now);

        Assert.Null(project.RepositoryLink!.LastSyncError);
    }

    [Theory]
    [InlineData(SyncStatus.NeverSynced)]
    [InlineData(SyncStatus.Queued)]
    [InlineData(SyncStatus.Syncing)]
    [InlineData(SyncStatus.Succeeded)]
    [InlineData(SyncStatus.Failed)]
    public void ASyncCanBeQueuedAndStartedFromEveryState(SyncStatus from)
    {
        // Redelivery (Syncing) and duplicate delivery (a final state) both start again.
        var (queued, queuedLink) = In(from);
        var (started, startedLink) = In(from);

        Assert.Equal(SyncTransition.Applied, queued.MarkSyncQueued(queuedLink, Now));
        Assert.Equal(SyncTransition.Applied, started.MarkSyncStarted(startedLink, Now));
        Assert.Equal(SyncStatus.Queued, queued.RepositoryLink!.SyncStatus);
        Assert.Equal(SyncStatus.Syncing, started.RepositoryLink!.SyncStatus);
    }

    [Theory]
    [InlineData(SyncStatus.NeverSynced)]
    [InlineData(SyncStatus.Queued)]
    [InlineData(SyncStatus.Succeeded)]
    [InlineData(SyncStatus.Failed)]
    public void AReportIsStaleUnlessTheLinkIsSyncing(SyncStatus from)
    {
        var (project, linkId) = In(from);
        var before = State(project);

        Assert.Equal(SyncTransition.Stale, project.RecordSyncSucceeded(linkId, Sha('b'), 9, [Remote("x")], Now.AddDays(1)));
        Assert.Equal(SyncTransition.Stale, project.RecordSyncFailed(linkId, RepositorySyncFailure.TimedOut, Now.AddDays(1)));
        Assert.Equal(before, State(project));
    }

    [Fact]
    public void EveryCommandIsANoOpForAnotherLinkId()
    {
        var (project, _) = Syncing();

        AssertAllStale(project, RepositoryLinkId.New());
    }

    [Fact]
    public void EveryCommandIsANoOpForAnUnlinkedLink()
    {
        var (project, linkId) = Syncing();
        project.UnlinkRepository(Role.Admin, []);

        AssertAllStale(project, linkId);
        Assert.Null(project.RepositoryLink);
    }

    [Fact]
    public void EveryCommandIsANoOpForTheOldLinkAfterARelink()
    {
        var (project, oldLinkId) = Syncing();
        project.UnlinkRepository(Role.Admin, []);
        project.LinkRepository(Url(), Branch(), null, Role.Admin, []);

        AssertAllStale(project, oldLinkId);
    }

    [Fact]
    public void AnUpdateDuringASyncMakesItsReportStaleOnceQueuedAgain()
    {
        var (project, linkId) = Syncing();
        project.UpdateRepositoryLink(Url(), Branch("develop"), RepositoryCredentialUpdate.Keep, Role.Admin, []);
        project.MarkSyncQueued(linkId, Now);

        var transition = project.RecordSyncSucceeded(linkId, Head, 1, [Remote("main")], Now);

        Assert.Equal(SyncTransition.Stale, transition);
        Assert.Equal(SyncStatus.Queued, project.RepositoryLink!.SyncStatus);
    }

    [Fact]
    public void ANewUrlDropsEverythingTheLastSyncReported()
    {
        var (project, _) = Synced();

        project.UpdateRepositoryLink(
            Url("https://github.com/org/other.git"), Branch(), RepositoryCredentialUpdate.Keep, Role.Admin, []);

        var link = project.RepositoryLink!;
        Assert.Equal(SyncStatus.NeverSynced, link.SyncStatus);
        Assert.False(link.HasSuccessfulSync);
        Assert.Null(link.LastSyncedAt);
        Assert.Null(link.LastSyncError);
        Assert.Null(link.HeadCommit);
        Assert.Null(link.RepositorySizeBytes);
        Assert.Empty(link.Branches);
    }

    [Fact]
    public void ANewDefaultBranchDropsOnlyTheHeadCommit()
    {
        var (project, _) = Synced();

        project.UpdateRepositoryLink(Url(), Branch("develop"), RepositoryCredentialUpdate.Keep, Role.Admin, []);

        var link = project.RepositoryLink!;
        Assert.Null(link.HeadCommit);
        Assert.Equal(Now, link.LastSyncedAt);
        Assert.Equal(1024, link.RepositorySizeBytes);
        Assert.Equal(2, link.Branches.Count);
    }

    [Fact]
    public void ACredentialChangeKeepsTheLastSync()
    {
        var (project, _) = Synced();

        project.UpdateRepositoryLink(Url(), Branch(), RepositoryCredentialUpdate.Clear, Role.Admin, []);

        Assert.Equal(Head, project.RepositoryLink!.HeadCommit);
        Assert.Equal(Now, project.RepositoryLink.LastSyncedAt);
        Assert.Equal(2, project.RepositoryLink.Branches.Count);
    }

    [Fact]
    public void EachSuccessReplacesTheSnapshotAndKeepsUnchangedEntries()
    {
        var (project, linkId) = Synced();
        var main = project.RepositoryLink!.Branches.Single(b => b.Name.Value == "main");

        ResyncSucceeds(project, linkId, Remote("main"), Remote("feature", 2, 'b'));

        Assert.Equal(["main", "feature"], project.RepositoryLink.Branches.Select(b => b.Name.Value));
        Assert.Same(main, project.RepositoryLink.Branches[0]);
    }

    [Fact]
    public void BranchNamesThatDifferOnlyInCaseAreDistinctAndExactDuplicatesAreNot()
    {
        var (project, linkId) = Linked();

        ResyncSucceeds(project, linkId, Remote("fix"), Remote("Fix"), Remote("fix", 3));

        Assert.Equal(["Fix", "fix"], project.RepositoryLink!.Branches.Select(b => b.Name.Value));
    }

    [Fact]
    public void TheSnapshotKeepsTheNewestBranchesUpToTheCapAndAlwaysTheDefaultOne()
    {
        var (project, linkId) = Linked();
        var branches = Enumerable.Range(0, RepositoryLink.MaxBranches + 20)
            .Select(i => Remote($"b{i:D4}", i))
            .Reverse()
            .Append(Remote("main", 10_000))
            .ToArray();

        ResyncSucceeds(project, linkId, branches);

        var names = project.RepositoryLink!.Branches.Select(b => b.Name.Value).ToList();
        Assert.Equal(500, RepositoryLink.MaxBranches);
        Assert.Equal(RepositoryLink.MaxBranches, names.Count);
        Assert.Equal("b0000", names[0]);
        Assert.Equal($"b{RepositoryLink.MaxBranches - 2:D4}", names[^2]);
        Assert.Equal("main", names[^1]);
    }

    [Fact]
    public void SuccessRejectsMissingValuesAndANegativeSize()
    {
        var (project, linkId) = Syncing();

        Assert.Throws<ArgumentNullException>(() => project.RecordSyncSucceeded(linkId, null!, 1, [], Now));
        Assert.Throws<ArgumentNullException>(() => project.RecordSyncSucceeded(linkId, Head, 1, null!, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => project.RecordSyncSucceeded(linkId, Head, -1, [], Now));
        Assert.Equal(SyncStatus.Syncing, project.RepositoryLink!.SyncStatus);
    }

    private static (Project Project, RepositoryLinkId LinkId) In(SyncStatus status)
    {
        var (project, linkId) = status switch
        {
            SyncStatus.NeverSynced => Linked(),
            SyncStatus.Syncing => Syncing(),
            SyncStatus.Succeeded => Synced(),
            _ => Linked(),
        };

        if (status == SyncStatus.Queued)
        {
            project.MarkSyncQueued(linkId, Now);
        }
        else if (status == SyncStatus.Failed)
        {
            project.MarkSyncStarted(linkId, Now);
            project.RecordSyncFailed(linkId, RepositorySyncFailure.NetworkError, Now);
        }

        Assert.Equal(status, project.RepositoryLink!.SyncStatus);
        return (project, linkId);
    }

    private static object? State(Project project) => project.RepositoryLink is not { } link
        ? null
        : (link.SyncStatus, link.LastSyncedAt, link.LastSyncError, link.HeadCommit, link.RepositorySizeBytes,
            string.Join(',', link.Branches.Select(b => b.Name.Value)));

    private static void AssertAllStale(Project project, RepositoryLinkId linkId)
    {
        var before = State(project);

        Assert.Equal(SyncTransition.Stale, project.MarkSyncQueued(linkId, Now));
        Assert.Equal(SyncTransition.Stale, project.MarkSyncStarted(linkId, Now));
        Assert.Equal(SyncTransition.Stale, project.RecordSyncSucceeded(linkId, Head, 1, [Remote("main")], Now));
        Assert.Equal(SyncTransition.Stale, project.RecordSyncFailed(linkId, RepositorySyncFailure.TimedOut, Now));
        Assert.Equal(before, State(project));
    }
}
