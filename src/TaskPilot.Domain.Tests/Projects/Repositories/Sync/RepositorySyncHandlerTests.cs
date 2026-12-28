using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Projects.Repositories.Sync;
using static TaskPilot.Domain.Tests.Projects.Projects.ProjectBuilder;

namespace TaskPilot.Domain.Tests.Projects.Repositories.Sync;

public class RepositorySyncHandlerTests
{
    private static readonly CommitSha Head = CommitSha.Create(new string('a', CommitSha.Length)).Value;

    private static readonly RepositorySyncOutcome Outcome =
        new(Head, 2048, [new RepositoryBranch(Branch(), Head, Now)]);

    // What happened, in order, across the repository, the store, the policy and the unit of work.
    private readonly List<string> log = [];
    private readonly Project project = WithLink();
    private readonly Store store;
    private readonly Policy policy;
    private readonly FakeProjects projects;
    private readonly UnitOfWork unitOfWork;

    public RepositorySyncHandlerTests()
    {
        store = new Store(log) { Result = () => Result.Success(Outcome) };
        policy = new Policy(log);
        projects = new FakeProjects(log, project);
        unitOfWork = new UnitOfWork(log, () => project.RepositoryLink?.SyncStatus);
        project.MarkSyncQueued(LinkId, Now);
    }

    private RepositoryLinkId LinkId => project.RepositoryLink!.Id;

    private RepositorySyncHandler Sut => new(projects, store, policy, unitOfWork);

    private static DateTimeOffset Finished() => Now.AddMinutes(5);

    private SyncRepository Message(RepositoryLinkId? linkId = null) => new(project.Id, linkId ?? LinkId, Now);

    [Fact]
    public async Task ASyncStoresTheDefaultBranchOfTheRemote()
    {
        var trunk = BranchName.Create("trunk").Value;
        store.Result = () => Result.Success(Outcome with { RemoteDefaultBranch = trunk });

        await Sut.HandleAsync(Message(), Finished);

        Assert.Equal(("main", trunk), (project.RepositoryLink!.DefaultBranch.Value, project.RepositoryLink.RemoteDefaultBranch));
    }

    [Fact]
    public async Task SuccessIsRecordedAfterSyncingWasSavedAndTheProjectReloaded()
    {
        var handled = await Sut.HandleAsync(Message(), Finished);

        Assert.Equal(RepositorySyncHandling.Succeeded, handled);
        Assert.Equal(["load", "save:Syncing", "policy", "store", "discard", "load", "save:Succeeded"], log);
        var link = project.RepositoryLink!;
        Assert.Equal(Head, link.HeadCommit);
        Assert.Equal(2048, link.RepositorySizeBytes);
        Assert.Equal(Now.AddMinutes(5), link.LastSyncedAt);
        Assert.Equal("main", Assert.Single(link.Branches).Name.Value);
    }

    [Fact]
    public async Task TheStoreGetsTheLinkAsItIsStoredWithTheCredentialStillEncrypted()
    {
        await Sut.HandleAsync(Message(), Finished);

        var target = Assert.Single(store.Targets);
        Assert.Equal(
            new RepositorySyncTarget(project.Id, LinkId, Url(), Branch(), Secret()),
            target);
    }

    [Fact]
    public async Task ARefusedHostFailsWithoutReachingTheStore()
    {
        policy.Refuse = true;

        var handled = await Sut.HandleAsync(Message(), Finished);

        Assert.Equal(RepositorySyncHandling.Failed, handled);
        Assert.Empty(store.Targets);
        Assert.Equal(SyncStatus.Failed, project.RepositoryLink!.SyncStatus);
        Assert.Equal(RepositorySyncFailures.HostNotAllowed, project.RepositoryLink.LastSyncError);
        Assert.Equal(["load", "save:Syncing", "policy", "discard", "load", "save:Failed"], log);
    }

    [Theory]
    [InlineData(RepositorySyncFailure.HostNotAllowed)]
    [InlineData(RepositorySyncFailure.AuthenticationFailed)]
    [InlineData(RepositorySyncFailure.RepositoryNotFound)]
    [InlineData(RepositorySyncFailure.DefaultBranchNotFound)]
    [InlineData(RepositorySyncFailure.TimedOut)]
    [InlineData(RepositorySyncFailure.RepositoryTooLarge)]
    [InlineData(RepositorySyncFailure.NetworkError)]
    public async Task EveryBusinessFailureIsRecordedWithItsFixedMessageAndHandled(RepositorySyncFailure reason)
    {
        store.Result = () => Result.Failure<RepositorySyncOutcome>(RepositorySyncFailures.ToError(reason));

        var handled = await Sut.HandleAsync(Message(), Finished);

        Assert.Equal(RepositorySyncHandling.Failed, handled);
        Assert.Equal(RepositorySyncFailures.MessageFor(reason), project.RepositoryLink!.LastSyncError);
        Assert.Equal("save:Failed", log[^1]);
    }

    [Fact]
    public async Task AnErrorTheStoreShouldNotReturnPropagates()
    {
        store.Result = () => Result.Failure<RepositorySyncOutcome>(DomainError.Failure("Something.Else", "text"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Sut.HandleAsync(Message(), Finished));
    }

    [Fact]
    public async Task AnInfrastructureExceptionPropagatesAndRecordsNothing()
    {
        store.Result = () => throw new IOException("disk full");

        await Assert.ThrowsAsync<IOException>(() => Sut.HandleAsync(Message(), Finished));

        Assert.Equal(SyncStatus.Syncing, project.RepositoryLink!.SyncStatus);
        Assert.Equal("store", log[^1]);
    }

    [Fact]
    public async Task AMessageForAnotherLinkChangesNothing()
    {
        var handled = await Sut.HandleAsync(Message(RepositoryLinkId.New()), Finished);

        Assert.Equal(RepositorySyncHandling.Stale, handled);
        Assert.Equal(["load"], log);
        Assert.Equal(SyncStatus.Queued, project.RepositoryLink!.SyncStatus);
    }

    [Fact]
    public async Task AMessageForAMissingProjectOrAnUnlinkedOneIsStale()
    {
        var missing = new SyncRepository(ProjectId.New(), LinkId, Now);
        Assert.Equal(RepositorySyncHandling.Stale, await Sut.HandleAsync(missing, Finished));

        var message = Message();
        project.UnlinkRepository(Role.Admin, []);

        Assert.Equal(RepositorySyncHandling.Stale, await Sut.HandleAsync(message, Finished));
        Assert.Empty(store.Targets);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReportForALinkRemovedWhileSyncingIsDropped(bool succeeded)
    {
        var message = Message();
        store.Result = () =>
        {
            project.UnlinkRepository(Role.Admin, []);
            return succeeded
                ? Result.Success(Outcome)
                : Result.Failure<RepositorySyncOutcome>(RepositorySyncFailures.ToError(RepositorySyncFailure.NetworkError));
        };

        Assert.Equal(RepositorySyncHandling.Stale, await Sut.HandleAsync(message, Finished));
        Assert.Equal("load", log[^1]);
    }

    [Fact]
    public async Task AReportOfASyncThatWasQueuedAgainIsDropped()
    {
        store.Result = () =>
        {
            project.MarkSyncQueued(LinkId, Now);
            return Result.Success(Outcome);
        };

        Assert.Equal(RepositorySyncHandling.Stale, await Sut.HandleAsync(Message(), Finished));
        Assert.Equal(SyncStatus.Queued, project.RepositoryLink!.SyncStatus);
        Assert.Null(project.RepositoryLink.LastSyncedAt);
    }

    [Fact]
    public async Task DeleteRemovesTheCloneOfARemovedLink()
    {
        var linkId = LinkId;
        project.UnlinkRepository(Role.Admin, []);

        var handled = await Sut.HandleAsync(new DeleteRepositoryClone(project.Id, linkId));

        Assert.Equal(RepositorySyncHandling.Deleted, handled);
        Assert.Equal((project.Id, linkId), Assert.Single(store.Deleted));
    }

    [Fact]
    public async Task DeleteWorksForAProjectThatNoLongerExists()
    {
        var message = new DeleteRepositoryClone(ProjectId.New(), RepositoryLinkId.New());

        Assert.Equal(RepositorySyncHandling.Deleted, await Sut.HandleAsync(message));
        Assert.Single(store.Deleted);
    }

    [Fact]
    public async Task DeleteNeverRemovesTheCloneOfTheCurrentLink()
    {
        var handled = await Sut.HandleAsync(new DeleteRepositoryClone(project.Id, LinkId));

        Assert.Equal(RepositorySyncHandling.Stale, handled);
        Assert.Empty(store.Deleted);
    }

    [Theory]
    [InlineData(SyncStatus.Queued)]
    [InlineData(SyncStatus.Syncing)]
    public async Task AbandoningAMessageLeavesTheLinkFailedSoItCanBeSyncedAgain(SyncStatus status)
    {
        if (status == SyncStatus.Syncing)
        {
            project.MarkSyncStarted(LinkId, Now);
        }

        var handled = await Sut.AbandonAsync(Message(), Finished);

        Assert.Equal(RepositorySyncHandling.Failed, handled);
        Assert.Equal(SyncStatus.Failed, project.RepositoryLink!.SyncStatus);
        Assert.Equal(RepositorySyncFailures.NetworkError, project.RepositoryLink.LastSyncError);
        Assert.Equal(["discard", "load", "save:Failed"], log);
    }

    [Fact]
    public async Task AbandoningDoesNotOverwriteAFinishedSyncOrAnotherLink()
    {
        Assert.Equal(RepositorySyncHandling.Stale, await Sut.AbandonAsync(Message(RepositoryLinkId.New()), Finished));

        await Sut.HandleAsync(Message(), Finished);

        Assert.Equal(RepositorySyncHandling.Stale, await Sut.AbandonAsync(Message(), Finished));
        Assert.Equal(SyncStatus.Succeeded, project.RepositoryLink!.SyncStatus);
    }

    [Fact]
    public async Task ALostFirstSaveIsRetriedOnceOnReloadedData()
    {
        unitOfWork.Conflicts[1] = null;

        var handled = await Sut.HandleAsync(Message(), Finished);

        Assert.Equal(RepositorySyncHandling.Succeeded, handled);
        Assert.Equal(
            ["load", "save:Syncing", "discard", "load", "save:Syncing", "policy", "store", "discard", "load", "save:Succeeded"], log);
    }

    [Fact]
    public async Task ASaveLostTwiceIsStaleAndTheCloneIsNotTouched()
    {
        unitOfWork.Conflicts[1] = null;
        unitOfWork.Conflicts[2] = null;

        var handled = await Sut.HandleAsync(Message(), Finished);

        Assert.Equal(RepositorySyncHandling.Stale, handled);
        Assert.Empty(store.Targets);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReportThatLosesItsSaveToANewRequestIsDroppedAfterTheReload(bool succeeded)
    {
        store.Result = () => succeeded
            ? Result.Success(Outcome)
            : Result.Failure<RepositorySyncOutcome>(RepositorySyncFailures.ToError(RepositorySyncFailure.NetworkError));
        // The second save is the report; the writer that beat it queued the link again.
        unitOfWork.Conflicts[2] = () => project.MarkSyncQueued(LinkId, Now);

        var handled = await Sut.HandleAsync(Message(), Finished);

        Assert.Equal(RepositorySyncHandling.Stale, handled);
        Assert.Equal(SyncStatus.Queued, project.RepositoryLink!.SyncStatus);
        Assert.Equal(["discard", "load"], log[^2..]);
    }

    [Fact]
    public async Task ANewMessageTakesOverAStaleSyncingLink()
    {
        project.MarkSyncStarted(LinkId, Now.AddHours(-1));

        var handled = await Sut.HandleAsync(Message(), Finished);

        Assert.Equal(RepositorySyncHandling.Succeeded, handled);
        Assert.Single(store.Targets);
    }

    private sealed class Store(List<string> log) : IRepositoryCloneStore
    {
        public required Func<Result<RepositorySyncOutcome>> Result { get; set; }

        public List<RepositorySyncTarget> Targets { get; } = [];

        public List<(ProjectId, RepositoryLinkId)> Deleted { get; } = [];

        public Task<Result<RepositorySyncOutcome>> SyncAsync(RepositorySyncTarget target, CancellationToken cancellationToken)
        {
            log.Add("store");
            Targets.Add(target);
            return Task.FromResult(Result());
        }

        public Task DeleteAsync(ProjectId projectId, RepositoryLinkId repositoryLinkId, CancellationToken cancellationToken)
        {
            Deleted.Add((projectId, repositoryLinkId));
            return Task.CompletedTask;
        }
    }

    private sealed class Policy(List<string> log) : IRepositoryUrlPolicy
    {
        public bool Refuse { get; set; }

        public Result EnsureAllowed(RepositoryUrl url)
        {
            log.Add("policy");
            return Refuse ? Result.Failure(ProjectErrors.RepositoryHostNotAllowed) : Result.Success();
        }
    }

    private sealed class FakeProjects(List<string> log, Project project) : IProjectRepository
    {
        public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default)
        {
            log.Add("load");
            return Task.FromResult(id == project.Id ? project : null);
        }

        public Task AddAsync(Project project, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(
            IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task UpdateAsync(Project project, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class UnitOfWork(List<string> log, Func<SyncStatus?> status) : IOptimisticUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            log.Add($"save:{status()}");
            return Task.FromResult(1);
        }

        public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
            where TId : notnull => throw new NotSupportedException();

        public Task<Result> SaveChangesAsync<TId>(
            AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
            where TId : notnull => throw new NotSupportedException();

        /// <summary>Which saves (1-based) are lost to a concurrent writer, and what that writer did.</summary>
        public Dictionary<int, Action?> Conflicts { get; } = [];

        private int saves;

        public async Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default)
        {
            await SaveChangesAsync(cancellationToken);
            if (!Conflicts.TryGetValue(++saves, out var writer))
            {
                return Result.Success();
            }

            writer?.Invoke();
            return Result.Failure(ConcurrencyErrors.PreconditionFailed);
        }

        public void DiscardChanges() => log.Add("discard");
    }
}
