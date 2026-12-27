using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Git;
using TaskPilot.Infrastructure.Git.Context;
using static TaskPilot.Api.Tests.Infrastructure.Git.Context.ContextTestSupport;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Context;

public sealed class RepositoryContextProviderTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly BareRepositoryFixture _repository = new();
    private readonly FakeLocator _locator = new();
    private readonly Project _project = Project.Create(
        ProjectName.Create("Shop").Value, ProjectKey.Create("SH").Value, null, false, Now).Value;

    public void Dispose() => _repository.Dispose();

    [Fact]
    public async Task ASyncedLinkGivesTheContextOfItsDefaultBranch()
    {
        var sha = _repository.Commit("main", ("order.txt", "order\n"));
        var linkId = Link();
        Sync(linkId, sha);

        var result = Success(await Get());

        Assert.Equal(sha, result.Commit);
        Assert.Contains("name=\"github.com/org/shop\" branch=\"main\"", result.Context, StringComparison.Ordinal);
        Assert.Equal((_project.Id, linkId), _locator.Asked);
    }

    [Fact]
    public async Task AProjectThatDoesNotExistIsNotSynced() =>
        Assert.Equal(ProjectErrors.RepositoryNotSynced, (await Get(ProjectId.New())).Error);

    [Fact]
    public async Task AProjectWithoutARepositoryIsNotSynced() =>
        Assert.Equal(ProjectErrors.RepositoryNotSynced, (await Get()).Error);

    [Fact]
    public async Task ALinkThatNeverSyncedIsNotSyncedEvenWithAClone()
    {
        _repository.Commit("main", ("order.txt", "order\n"));
        var linkId = Link();
        _project.MarkSyncStarted(linkId, Now);
        _project.RecordSyncFailed(linkId, RepositorySyncFailure.NetworkError, Now);

        Assert.Equal(ProjectErrors.RepositoryNotSynced, (await Get()).Error);
        Assert.Null(_locator.Asked);
    }

    [Fact]
    public async Task ASyncedLinkWithoutACloneIsNotSynced()
    {
        var sha = _repository.Commit("main", ("order.txt", "order\n"));
        Sync(Link(), sha);
        _locator.Path = null;

        Assert.Equal(ProjectErrors.RepositoryNotSynced, (await Get()).Error);
    }

    [Fact]
    public async Task ALaterFailedSyncKeepsTheContextAvailable()
    {
        var sha = _repository.Commit("main", ("order.txt", "order\n"));
        var linkId = Link();
        Sync(linkId, sha);
        _project.MarkSyncStarted(linkId, Now);
        _project.RecordSyncFailed(linkId, RepositorySyncFailure.NetworkError, Now);

        Assert.True((await Get()).IsSuccess);
    }

    [Fact]
    public async Task ANewDefaultBranchIsUsedAlthoughTheHeadCommitIsNotKnownYet()
    {
        var sha = _repository.Commit("main", ("order.txt", "order\n"));
        var develop = _repository.Commit("develop", ("order.txt", "develop\n"));
        Sync(Link(), sha);
        _project.UpdateRepositoryLink(
            _project.RepositoryLink!.Url, BranchName.Create("develop").Value, RepositoryCredentialUpdate.Keep, Role.Admin, []);
        Assert.Null(_project.RepositoryLink.HeadCommit);

        Assert.Equal(develop, Success(await Get()).Commit);
    }

    [Fact]
    public async Task AnUnknownBranchIsNotFound()
    {
        var sha = _repository.Commit("main", ("order.txt", "order\n"));
        Sync(Link(), sha);

        Assert.Equal(ProjectErrors.BranchNotFound, (await Get(branch: "missing")).Error);
    }

    [Fact]
    public void TheRegistrationAddsTheProviderAndTheEstimator()
    {
        var services = new ServiceCollection().AddRepositoryContext();
        services.AddSingleton<IProjectRepository>(new FakeProjects(_project));
        services.AddSingleton<IRepositoryCloneLocator>(_locator);

        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope();

        Assert.IsType<RepositoryContextProvider>(scope.ServiceProvider.GetRequiredService<IRepositoryContextProvider>());
        Assert.IsType<CharacterTokenEstimator>(provider.GetRequiredService<ITokenEstimator>());
    }

    private RepositoryLinkId Link()
    {
        _project.LinkRepository(
            RepositoryUrl.Create("https://github.com/org/shop.git").Value, BranchName.Create("main").Value, null, Role.Admin, []);
        _locator.Path = _repository.Path;
        return _project.RepositoryLink!.Id;
    }

    private void Sync(RepositoryLinkId linkId, string head)
    {
        _project.MarkSyncStarted(linkId, Now);
        var commit = CommitSha.Create(head).Value;
        _project.RecordSyncSucceeded(
            linkId, commit, 1, [new RepositoryBranch(BranchName.Create("main").Value, commit, Now)], Now);
    }

    private Task<TaskPilot.Domain.Common.Results.Result<RepositoryContextResult>> Get(
        ProjectId? projectId = null, string? branch = null) =>
        new RepositoryContextProvider(
                new FakeProjects(_project), _locator, new RepositoryContextBuilder(new CharacterTokenEstimator()))
            .GetContextAsync(Request("order", 2000, branch, projectId: projectId ?? _project.Id), CancellationToken.None);

    private sealed class FakeLocator : IRepositoryCloneLocator
    {
        public string? Path { get; set; }

        public (ProjectId, RepositoryLinkId)? Asked { get; private set; }

        public bool TryGetClonePath(ProjectId projectId, RepositoryLinkId linkId, [MaybeNullWhen(false)] out string path)
        {
            Asked = (projectId, linkId);
            path = Path;
            return path is not null;
        }

        public bool TryGetPreviousClonePath(ProjectId projectId, RepositoryLinkId linkId, [MaybeNullWhen(false)] out string path) =>
            throw new NotSupportedException();
    }

    // The provider only reads: every other member fails the test if it is called.
    private sealed class FakeProjects(Project project) : IProjectRepository
    {
        public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(id == project.Id ? project : null);

        public Task AddAsync(Project added, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task UpdateAsync(Project updated, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(
            IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(
            UserId userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
