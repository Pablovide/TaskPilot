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
        Assert.Equal(ProjectErrors.NotFound, (await f.Sut.GetAsync(ProjectId.New())).Error);
        var project = f.AddProject();
        f.Access.DeniedProjects.Add(project.Id);
        Assert.Equal(ProjectErrors.NotFound, (await f.Sut.GetAsync(project.Id)).Error);
        f.Access.DeniedProjects.Clear();
        Assert.Equal(ProjectErrors.RepositoryNotLinked, (await f.Sut.GetAsync(project.Id)).Error);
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
        project.MarkSyncStarted(project.RepositoryLink!.Id);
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
        project.MarkSyncStarted(link.Id);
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

        public Fixture()
        {
            Protector = new FakeProtector(Order);
            Dispatcher = new FakeDispatcher(Order);
            Sut = new ProjectRepositoryService(new ProjectAccessGuard(_projects, _tasks, Access), _projects,
                new FakeUow(Order), Policy, Protector, Dispatcher);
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
        public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate) where TId : notnull => 1;
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);
        public Task<Result> SaveChangesAsync<TId>(AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default) where TId : notnull => SaveCheckedAsync(cancellationToken);
        public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default) { order.Add("save"); return Task.FromResult(Result.Success()); }
        public void DiscardChanges() { }
    }

    private sealed class FakeDispatcher(List<string> order) : IRepositorySyncDispatcher
    {
        public bool ThrowNextSync { get; set; }
        public Task DispatchAsync(SyncRepository message, CancellationToken cancellationToken = default)
        {
            order.Add("publish:sync");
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
