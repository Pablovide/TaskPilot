using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Tests.Projects.Projects;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;

namespace TaskPilot.Domain.Tests.Projects.Repositories;

public sealed class ProjectRepositoryServiceTests
{
    private static readonly DateTimeOffset Now = ProjectBuilder.Now;

    [Fact]
    public async Task GetReturnsNotFoundForMissingOrInaccessibleProjectAndNotLinkedForEmptyProject()
    {
        var f = new Fixture();
        Assert.Equal(ProjectErrors.NotFound, (await f.Sut.GetAsync(ProjectId.New(), Now)).Error);
        var project = f.AddProject();
        f.Access.DeniedProjects.Add(project.Id);
        Assert.Equal(ProjectErrors.NotFound, (await f.Sut.GetAsync(project.Id, Now)).Error);
        f.Access.DeniedProjects.Clear();
        Assert.Equal(ProjectErrors.RepositoryNotLinked, (await f.Sut.GetAsync(project.Id, Now)).Error);
    }

    [Fact]
    public async Task ADisconnectDuringTheCommitOrThePublishDoesNotStopThePublish()
    {
        var f = new Fixture();
        var project = f.AddProject();
        using var request = new CancellationTokenSource();
        f.Uow.OnSave = token =>
        {
            request.Cancel(); // the client goes away while the database commits
            Assert.False(token.IsCancellationRequested);
        };
        var published = false;
        f.Dispatcher.OnSync = token =>
        {
            Assert.NotEqual(request.Token, token);
            Assert.True(token.CanBeCanceled);
            token.ThrowIfCancellationRequested();
            published = true;
            return Task.CompletedTask;
        };

        var linked = await f.Sut.LinkAsync(project.Id, "https://github.com/org/repo.git", "main", null, Role.Admin, [], Now, ct: request.Token);

        Assert.True(linked.IsSuccess);
        Assert.True(published);
        Assert.Equal(SyncStatus.Queued, linked.Value.SyncStatus);
    }

    [Fact]
    public async Task APublishCancelledAfterADisconnectIsRecordedAsFailed()
    {
        var f = new Fixture();
        var project = f.AddProject();
        await f.Link(project.Id);
        using var request = new CancellationTokenSource();
        f.Dispatcher.OnSync = _ =>
        {
            request.Cancel();
            throw new OperationCanceledException(request.Token);
        };
        f.Uow.OnSave = token => Assert.False(token.IsCancellationRequested);

        var updated = await f.Sut.UpdateAsync(project.Id, "https://github.com/org/repo.git", "develop",
            CredentialInput.Keep, Role.Admin, [], Now, ct: request.Token);

        Assert.True(updated.IsSuccess);
        Assert.Equal(SyncStatus.Failed, project.RepositoryLink!.SyncStatus);
        Assert.Equal(RepositorySyncFailures.NetworkError, project.RepositoryLink.LastSyncError);
    }

    [Fact]
    public async Task APublishThatHangsEndsAtItsOwnTimeoutAndIsRecordedAsFailed()
    {
        var f = new Fixture(afterRequestTimeout: TimeSpan.FromMilliseconds(100));
        var project = f.AddProject();
        f.Dispatcher.OnSync = token => Task.Delay(Timeout.Infinite, token);

        var linked = await f.Link(project.Id);

        Assert.Equal(SyncStatus.Failed, linked.Value.SyncStatus);
    }

    [Theory]
    [InlineData(SyncStatus.Queued)]
    [InlineData(SyncStatus.Syncing)]
    public async Task APendingSyncIsQueuedAgainOnlyOnceItIsStale(SyncStatus status)
    {
        var f = new Fixture();
        var project = f.AddProject();
        await f.Link(project.Id);
        if (status == SyncStatus.Syncing) project.MarkSyncStarted(project.RepositoryLink!.Id, Now);
        f.Order.Clear();

        var limit = Now + Fixture.StaleAfter;
        var fresh = await f.Sut.SyncAsync(project.Id, limit);
        Assert.Equal(status, fresh.Value.SyncStatus);
        Assert.False(fresh.Value.SyncStale);
        Assert.Empty(f.Order);

        var later = limit.AddSeconds(1);
        Assert.True((await f.Sut.GetAsync(project.Id, later)).Value.SyncStale);
        var recovered = await f.Sut.SyncAsync(project.Id, later);
        Assert.Equal(SyncStatus.Queued, recovered.Value.SyncStatus);
        Assert.False(recovered.Value.SyncStale);
        Assert.Equal(later, project.RepositoryLink!.SyncStateChangedAt);
        Assert.Equal(["save", "publish:sync"], f.Order);
    }

    [Fact]
    public async Task ASyncThatLosesItsSaveAnswersWithTheStoredStateAndPublishesNothing()
    {
        var f = new Fixture();
        var project = f.AddProject();
        await f.Link(project.Id);
        var linkId = project.RepositoryLink!.Id;
        project.MarkSyncStarted(linkId, Now);
        project.RecordSyncFailed(linkId, RepositorySyncFailure.TimedOut, Now);
        f.Order.Clear();
        f.Uow.Conflicts = 1;
        // What the reload finds: another request queued the sync first.
        f.Uow.OnDiscard = () => project.MarkSyncQueued(linkId, Now);

        var synced = await f.Sut.SyncAsync(project.Id, Now);

        Assert.True(synced.IsSuccess);
        Assert.Equal(SyncStatus.Queued, synced.Value.SyncStatus);
        Assert.Equal(["save", "discard"], f.Order);
    }

    [Fact]
    public async Task LinkUpdateAndUnlinkThatLoseTheirSaveAnswerConflictAndPublishNothing()
    {
        var f = new Fixture();
        var other = f.AddProject();
        f.Uow.Conflicts = 1;
        Assert.Equal(ConcurrencyErrors.Conflict, (await f.Link(other.Id)).Error);

        var project = f.AddProject();
        await f.Link(project.Id);
        f.Order.Clear();
        f.Uow.Conflicts = 1;
        Assert.Equal(ConcurrencyErrors.Conflict,
            (await f.Update(project.Id, url: "https://github.com/org/other.git")).Error);
        f.Uow.Conflicts = 1;
        Assert.Equal(ConcurrencyErrors.Conflict, (await f.Sut.UnlinkAsync(project.Id, Role.Admin, [])).Error);
        Assert.DoesNotContain(f.Order, entry => entry.StartsWith("publish", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFailedPublishWhoseCompensationLosesItsSaveAnswersWithTheStoredState()
    {
        var f = new Fixture();
        var project = f.AddProject();
        f.Dispatcher.OnSync = _ =>
        {
            f.Uow.Conflicts = 1;
            // The message arrived after all and the Worker started: that is what is stored.
            f.Uow.OnDiscard = () => project.MarkSyncStarted(project.RepositoryLink!.Id, Now);
            throw new InvalidOperationException("broker");
        };

        var linked = await f.Link(project.Id);

        Assert.Equal(SyncStatus.Syncing, linked.Value.SyncStatus);
    }

    [Fact]
    public async Task LinkCoversNotFoundSyntaxPolicySecondLinkAndCredentialProtection()
    {
        var f = new Fixture();
        Assert.Equal(ProjectErrors.NotFound, (await f.Link(ProjectId.New())).Error);
        var project = f.AddProject();
        f.Access.DeniedProjects.Add(project.Id);
        Assert.Equal(ProjectErrors.NotFound, (await f.Link(project.Id)).Error);
        f.Access.DeniedProjects.Clear();
        Assert.Equal(CommonErrors.BranchNameInvalid, (await f.Link(project.Id, branch: "bad branch")).Error);
        Assert.Equal(ProjectErrors.RepositoryUrlInvalid, (await f.Link(project.Id, url: "not a url")).Error);
        Assert.Equal(ProjectErrors.RepositoryUrlSchemeNotAllowed, (await f.Link(project.Id, url: "http://github.com/org/repo")).Error);
        f.Policy.Allow = false;
        Assert.Equal(ProjectErrors.RepositoryHostNotAllowed, (await f.Link(project.Id)).Error);
        f.Policy.Allow = true;
        f.Protector.Fail = true;
        Assert.Equal(CommonErrors.EncryptedSecretEmpty, (await f.Link(project.Id, token: "ghp-unprotectable")).Error);
        f.Protector.Fail = false;
        var linked = await f.Link(project.Id, token: "ghp-plaintext-canary");
        Assert.True(linked.IsSuccess);
        Assert.Contains("protect:ghp-plaintext-canary", f.Protector.Calls);
        Assert.Equal("ciphertext", project.RepositoryLink!.Credential!.Ciphertext);
        Assert.Equal(ProjectErrors.RepositoryAlreadyLinked, (await f.Link(project.Id)).Error);
    }

    [Fact]
    public async Task LinkSavesBeforePublishing()
    {
        var f = new Fixture();
        var project = f.AddProject();
        Assert.True((await f.Link(project.Id)).IsSuccess);
        Assert.Equal(["save", "publish:sync"], f.Order);
    }

    [Fact]
    public async Task UpdateCoversNotFoundNotLinkedSyntaxPolicyAccessAndNoChangeDoesNotPublish()
    {
        var f = new Fixture();
        Assert.Equal(ProjectErrors.NotFound, (await f.Update(ProjectId.New())).Error);
        var project = f.AddProject();
        Assert.Equal(ProjectErrors.RepositoryNotLinked, (await f.Update(project.Id)).Error);
        await f.Link(project.Id);
        f.Order.Clear();
        Assert.True((await f.Update(project.Id)).IsSuccess);
        Assert.Empty(f.Order);
        Assert.Equal(ProjectErrors.RepositoryUrlSchemeNotAllowed,
            (await f.Update(project.Id, url: "ssh://git@github.com/org/repo")).Error);
        Assert.Equal(ProjectErrors.RepositoryUrlInvalid, (await f.Update(project.Id, url: "not a url")).Error);
        f.Policy.Allow = false;
        Assert.Equal(ProjectErrors.RepositoryHostNotAllowed, (await f.Update(project.Id)).Error);
        f.Policy.Allow = true;
        f.Protector.Fail = true;
        Assert.Equal(CommonErrors.EncryptedSecretEmpty,
            (await f.Sut.UpdateAsync(project.Id, "https://github.com/org/repo.git", "main",
                new CredentialInput.ReplaceInput("ghp-unprotectable"), Role.Admin, [], Now)).Error);
        f.Protector.Fail = false;
        f.Access.DeniedProjects.Add(project.Id);
        Assert.Equal(ProjectErrors.NotFound, (await f.Update(project.Id)).Error);
    }

    [Fact]
    public async Task UnlinkCoversNotFoundNotLinkedAndPublishesDeleteAfterSave()
    {
        var f = new Fixture();
        Assert.Equal(ProjectErrors.NotFound, (await f.Sut.UnlinkAsync(ProjectId.New(), Role.Admin, [])).Error);
        var project = f.AddProject();
        f.Access.DeniedProjects.Add(project.Id);
        Assert.Equal(ProjectErrors.NotFound, (await f.Sut.UnlinkAsync(project.Id, Role.Admin, [])).Error);
        f.Access.DeniedProjects.Clear();
        Assert.Equal(ProjectErrors.RepositoryNotLinked, (await f.Sut.UnlinkAsync(project.Id, Role.Admin, [])).Error);
        await f.Link(project.Id);
        f.Order.Clear();
        Assert.True((await f.Sut.UnlinkAsync(project.Id, Role.Admin, [])).IsSuccess);
        Assert.Equal(["save", "publish:delete"], f.Order);
    }

    [Fact]
    public async Task UnlinkSucceedsWhenTheDeletePublishFailsAfterTheCommit()
    {
        var f = new Fixture();
        var project = f.AddProject();
        await f.Link(project.Id);
        f.Dispatcher.ThrowNextDelete = true;
        Assert.True((await f.Sut.UnlinkAsync(project.Id, Role.Admin, [])).IsSuccess);
        Assert.Null(project.RepositoryLink);
    }

    [Fact]
    public async Task SyncCoversAccessArchivedMissingIdempotencyAndDispatchRecovery()
    {
        var f = new Fixture();
        Assert.Equal(ProjectErrors.NotFound, (await f.Sut.SyncAsync(ProjectId.New(), Now)).Error);
        var project = f.AddProject();
        f.Access.DeniedProjects.Add(project.Id);
        Assert.Equal(ProjectErrors.NotFound, (await f.Sut.SyncAsync(project.Id, Now)).Error);
        f.Access.DeniedProjects.Clear();
        Assert.Equal(ProjectErrors.RepositoryNotLinked, (await f.Sut.SyncAsync(project.Id, Now)).Error);
        await f.Link(project.Id);
        project.Archive();
        Assert.Equal(ProjectErrors.Archived, (await f.Sut.SyncAsync(project.Id, Now)).Error);
        project.Unarchive();
        f.Order.Clear();
        Assert.True((await f.Sut.SyncAsync(project.Id, Now)).IsSuccess); // already Queued
        Assert.Empty(f.Order);
        project.MarkSyncStarted(project.RepositoryLink!.Id, Now);
        Assert.True((await f.Sut.SyncAsync(project.Id, Now)).IsSuccess); // already Syncing
        Assert.Empty(f.Order);

        f.Dispatcher.ThrowNextSync = true;
        project.RecordSyncFailed(project.RepositoryLink!.Id, RepositorySyncFailure.NetworkError, Now);
        // The failed dispatcher recovery is exercised from a fresh Failed state.
        f.Order.Clear();
        Assert.True((await f.Sut.SyncAsync(project.Id, Now)).IsSuccess);
        Assert.Equal(SyncStatus.Failed, project.RepositoryLink!.SyncStatus);
        Assert.Equal(RepositorySyncFailures.NetworkError, project.RepositoryLink.LastSyncError);
        Assert.Equal(["save", "publish:sync", "save"], f.Order);
        f.Order.Clear();
        Assert.True((await f.Sut.SyncAsync(project.Id, Now)).IsSuccess);
        Assert.Equal(["save", "publish:sync"], f.Order);
    }

    [Fact]
    public async Task ListBranchesCoversAccessNoLinkNotSyncedAndOrdersDefaultFirst()
    {
        var f = new Fixture();
        Assert.Equal(ProjectErrors.NotFound, (await f.Sut.ListBranchesAsync(ProjectId.New())).Error);
        var project = f.AddProject();
        f.Access.DeniedProjects.Add(project.Id);
        Assert.Equal(ProjectErrors.NotFound, (await f.Sut.ListBranchesAsync(project.Id)).Error);
        f.Access.DeniedProjects.Clear();
        Assert.Equal(ProjectErrors.RepositoryNotLinked, (await f.Sut.ListBranchesAsync(project.Id)).Error);
        await f.Link(project.Id);
        Assert.Equal(ProjectErrors.RepositoryNotSynced, (await f.Sut.ListBranchesAsync(project.Id)).Error);
        var link = project.RepositoryLink!;
        project.MarkSyncStarted(link.Id, Now);
        project.RecordSyncSucceeded(link.Id, CommitSha.Create(new string('a', 40)).Value, 10,
        [
            new RepositoryBranch(BranchName.Create("old").Value, CommitSha.Create(new string('b', 40)).Value, Now.AddDays(-1)),
            new RepositoryBranch(BranchName.Create("main").Value, CommitSha.Create(new string('c', 40)).Value, Now.AddDays(-2)),
        ], Now);
        var listed = await f.Sut.ListBranchesAsync(project.Id);
        Assert.True(listed.IsSuccess);
        Assert.Equal(["main", "old"], listed.Value.Select(b => b.Name));
        Assert.True(listed.Value[0].IsDefault);
    }

    [Fact]
    public async Task ChangingOnlyTheAgentPushSwitchIsSavedWithoutASync()
    {
        var f = new Fixture();
        var project = f.AddProject();
        await f.Link(project.Id, token: "ghp-plaintext-canary");
        SyncWithRemoteDefault(project, "main");
        f.Order.Clear();

        var enabled = await f.Sut.UpdateAsync(project.Id, "https://github.com/org/repo.git", "main", CredentialInput.Keep, Role.Admin, [], Now, true);

        Assert.True(enabled.Value.AllowAgentPush);
        Assert.Equal(["save"], f.Order);
        f.Order.Clear();
        Assert.True((await f.Update(project.Id)).Value.AllowAgentPush); // absent: unchanged, nothing to save
        Assert.Empty(f.Order);

        var moved = await f.Sut.UpdateAsync(project.Id, "https://github.com/org/other.git", "main", CredentialInput.Keep, Role.Admin, [], Now, true);
        Assert.False(moved.Value.AllowAgentPush);
        Assert.Equal(["save", "publish:sync"], f.Order);
    }

    [Fact]
    public async Task SwitchingPushOnReadsTheRemoteDefaultBranch()
    {
        // A link of before the column: synced, but nobody has read the default branch of the remote.
        var f = new Fixture();
        var project = f.AddProject();
        await f.Link(project.Id, token: "ghp-plaintext-canary");
        SyncWithRemoteDefault(project, null);
        f.Order.Clear();

        var enabled = await Switch(true);

        Assert.Equal((true, SyncStatus.Queued), (enabled.Value.AllowAgentPush, enabled.Value.SyncStatus));
        Assert.Equal(["save", "publish:sync"], f.Order);

        // Known from here on: switching off and on again reads nothing.
        SyncWithRemoteDefault(project, "trunk");
        Assert.Equal("trunk", project.RepositoryLink!.RemoteDefaultBranch!.Value);
        f.Order.Clear();
        await Switch(false);
        await Switch(true);
        Assert.Equal(["save", "save"], f.Order);

        // Another repository has another default branch.
        await f.Update(project.Id, "https://github.com/org/other.git");
        Assert.Null(project.RepositoryLink.RemoteDefaultBranch);

        Task<Result<ProjectRepositorySnapshot>> Switch(bool on) => f.Sut.UpdateAsync(
            project.Id, "https://github.com/org/repo.git", "main", CredentialInput.Keep, Role.Admin, [], Now, on);
    }

    private static void SyncWithRemoteDefault(Project project, string? remoteDefault)
    {
        var link = project.RepositoryLink!.Id;
        project.MarkSyncStarted(link, Now);
        Assert.Equal(SyncTransition.Applied, project.RecordSyncSucceeded(
            link, CommitSha.Create(new string('a', 40)).Value, 1, [], Now, remoteDefault is null ? null : BranchName.Create(remoteDefault).Value));
    }

    private sealed class Fixture
    {
        private readonly FakeProjectRepository _projects = new();
        private readonly FakeTaskItemRepository _tasks = new();
        public FakeProjectAccessService Access { get; } = new();
        public FakePolicy Policy { get; } = new();
        public FakeProtector Protector { get; }
        public FakeDispatcher Dispatcher { get; }
        public List<string> Order { get; } = [];
        public ProjectRepositoryService Sut { get; }
        public FakeUow Uow { get; }
        public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(420);

        public Fixture(TimeSpan? afterRequestTimeout = null)
        {
            Protector = new FakeProtector(Order);
            Dispatcher = new FakeDispatcher(Order);
            Uow = new FakeUow(Order);
            Sut = new ProjectRepositoryService(new ProjectAccessGuard(_projects, _tasks, Access), _projects,
                Uow, Policy, Protector, Dispatcher,
                new RepositorySyncTiming(StaleAfter, afterRequestTimeout ?? TimeSpan.FromSeconds(30)));
        }

        public Project AddProject()
        {
            var project = ProjectBuilder.NewProject();
            _projects.Items.Add(project);
            return project;
        }

        public Task<Result<ProjectRepositorySnapshot>> Link(ProjectId id, string url = "https://github.com/org/repo.git", string? token = null, string branch = "main") =>
            Sut.LinkAsync(id, url, branch, token, Role.Admin, [], Now);

        public Task<Result<ProjectRepositorySnapshot>> Update(ProjectId id, string url = "https://github.com/org/repo.git") =>
            Sut.UpdateAsync(id, url, "main", CredentialInput.Keep, Role.Admin, [], Now);
    }

    private sealed class FakePolicy : IRepositoryUrlPolicy
    {
        public bool Allow { get; set; } = true;
        public Result EnsureAllowed(RepositoryUrl url) => Allow ? Result.Success() : Result.Failure(ProjectErrors.RepositoryHostNotAllowed);
    }

    private sealed class FakeProtector(List<string> calls) : IRepositoryCredentialProtector
    {
        public List<string> Calls { get; } = calls;
        public bool Fail { get; set; }
        public Result<EncryptedSecret> Protect(string plaintext)
        {
            Calls.Add("protect:" + plaintext);
            return Fail ? Result.Failure<EncryptedSecret>(CommonErrors.EncryptedSecretEmpty) : EncryptedSecret.Create("ciphertext");
        }
    }

    private sealed class FakeUow(List<string> order) : IOptimisticUnitOfWork
    {
        public int Conflicts { get; set; }
        public Action<CancellationToken>? OnSave { get; set; }
        public Action? OnDiscard { get; set; }
        public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate) where TId : notnull => 1;
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);
        public Task<Result> SaveChangesAsync<TId>(AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default) where TId : notnull => SaveCheckedAsync(cancellationToken);
        public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default)
        {
            order.Add("save");
            OnSave?.Invoke(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (Conflicts == 0) return Task.FromResult(Result.Success());
            Conflicts--;
            return Task.FromResult(Result.Failure(ConcurrencyErrors.PreconditionFailed));
        }

        // Stands for the reload after a lost save: it applies what the other writer stored.
        public void DiscardChanges()
        {
            if (OnDiscard is not { } reload) return;
            order.Add("discard");
            OnDiscard = null;
            reload();
        }
    }

    private sealed class FakeDispatcher(List<string> order) : IRepositorySyncDispatcher
    {
        public bool ThrowNextSync { get; set; }
        public Func<CancellationToken, Task>? OnSync { get; set; }
        public Task DispatchAsync(SyncRepository message, CancellationToken cancellationToken = default)
        {
            order.Add("publish:sync");
            if (OnSync is not null) return OnSync(cancellationToken);
            if (ThrowNextSync) { ThrowNextSync = false; throw new InvalidOperationException("broker"); }
            return Task.CompletedTask;
        }
        public bool ThrowNextDelete { get; set; }
        public Task DispatchAsync(DeleteRepositoryClone message, CancellationToken cancellationToken = default)
        {
            order.Add("publish:delete");
            if (ThrowNextDelete) { ThrowNextDelete = false; throw new InvalidOperationException("broker"); }
            return Task.CompletedTask;
        }
    }
}
