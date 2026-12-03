using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using static TaskPilot.Domain.Tests.Projects.Projects.ProjectBuilder;

namespace TaskPilot.Domain.Tests.Projects.Projects;

/// <summary>The 3.5b review 1 rules of the link: where a kept token may go (R1-03) and when a pending sync is stale (R1-02).</summary>
public class ProjectRepositoryReviewRulesTests
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(420);

    [Theory]
    [InlineData("https://github.com/org/other.git", true)]
    [InlineData("https://GitHub.com/org/repo.git", true)]
    [InlineData("https://github.com:443/org/other.git", true)]
    [InlineData("https://gitlab.com/org/repo.git", false)]
    [InlineData("https://github.com.example.org/org/repo.git", false)]
    [InlineData("https://github.com:8443/org/repo.git", false)]
    public void KeepKeepsTheCredentialOnlyOnTheSameHostAndPort(string url, bool kept)
    {
        var project = WithLink();

        var result = project.UpdateRepositoryLink(Url(url), Branch(), RepositoryCredentialUpdate.Keep, Role.Admin, []);

        Assert.True(result.IsSuccess);
        Assert.Equal(kept ? Secret() : null, project.RepositoryLink!.Credential);
    }

    [Fact]
    public void LeavingANonDefaultPortDropsTheKeptCredentialToo()
    {
        var project = WithLink();
        project.UpdateRepositoryLink(
            Url("https://github.com:8443/org/repo.git"), Branch(), RepositoryCredentialUpdate.Replace(Secret("other")), Role.Admin, []);

        project.UpdateRepositoryLink(Url(), Branch(), RepositoryCredentialUpdate.Keep, Role.Admin, []);

        Assert.Null(project.RepositoryLink!.Credential);
    }

    [Fact]
    public void AReplacementIsStoredForTheNewHost()
    {
        var project = WithLink();

        project.UpdateRepositoryLink(
            Url("https://gitlab.com/org/repo.git"), Branch(), RepositoryCredentialUpdate.Replace(Secret("new")), Role.Admin, []);

        Assert.Equal(Secret("new"), project.RepositoryLink!.Credential);
    }

    [Fact]
    public void TheStateStartRestartsWithEveryQueueAndAttemptAndEndsWithTheSync()
    {
        var project = WithLink();
        var link = project.RepositoryLink!;
        Assert.Null(link.SyncStateChangedAt);

        project.MarkSyncQueued(link.Id, Now);
        Assert.Equal(Now, link.SyncStateChangedAt);
        project.MarkSyncStarted(link.Id, Now.AddMinutes(1));
        Assert.Equal(Now.AddMinutes(1), link.SyncStateChangedAt);
        project.MarkSyncStarted(link.Id, Now.AddMinutes(2));
        Assert.Equal(Now.AddMinutes(2), link.SyncStateChangedAt);
        project.RecordSyncFailed(link.Id, RepositorySyncFailure.TimedOut, Now.AddMinutes(3));
        Assert.Null(link.SyncStateChangedAt);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APendingSyncIsStaleOnlyAfterTheLimit(bool started)
    {
        var project = WithLink();
        var link = project.RepositoryLink!;
        _ = started ? project.MarkSyncStarted(link.Id, Now) : project.MarkSyncQueued(link.Id, Now);

        Assert.False(link.IsSyncStale(Now, StaleAfter));
        Assert.False(link.IsSyncStale(Now + StaleAfter, StaleAfter));
        Assert.True(link.IsSyncStale(Now + StaleAfter + TimeSpan.FromSeconds(1), StaleAfter));
    }

    [Fact]
    public void ALinkThatIsNotPendingIsNeverStale()
    {
        var project = WithLink();
        var link = project.RepositoryLink!;
        var later = Now.AddDays(1);
        Assert.False(link.IsSyncStale(later, StaleAfter));

        project.MarkSyncStarted(link.Id, Now);
        project.RecordSyncFailed(link.Id, RepositorySyncFailure.NetworkError, Now);

        Assert.False(link.IsSyncStale(later, StaleAfter));
    }
}
