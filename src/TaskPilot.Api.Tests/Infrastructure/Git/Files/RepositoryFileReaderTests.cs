using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using LibGit2Sharp;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Infrastructure.Git;
using TaskPilot.Infrastructure.Git.Files;
using TaskPilot.Api.Tests.Infrastructure.Git.Context;
using ReadStatus = TaskPilot.Domain.Agents.Llm.FileStatus;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Files;

public sealed class RepositoryFileReaderTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private readonly BareRepositoryFixture _fixture = new();
    private readonly Project _project = Project.Create(ProjectName.Create("Reader").Value, ProjectKey.Create("RD").Value, null, false, Now).Value;
    private readonly Locator _locator = new();
    private readonly FakeProjects _projects;
    private readonly RepositoryFileReader _reader;
    private RepositoryLinkId _linkId;

    public RepositoryFileReaderTests()
    {
        _projects = new FakeProjects(_project);
        _reader = new RepositoryFileReader(_projects, _locator);
        _project.LinkRepository(RepositoryUrl.Create("https://github.com/org/repo").Value,
            BranchName.Create("main").Value, null, Role.Admin, []);
        _linkId = _project.RepositoryLink!.Id;
        _locator.Path = _fixture.Path;
    }

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task FileReaderResolveBaseDefaultBranchHead()
    {
        var sha = _fixture.Commit("main", ("README", "hello")); Sync(sha);
        var result = await _reader.ResolveBaseAsync(_project.Id, null, default);
        Assert.True(result.IsSuccess); Assert.Equal(sha, result.Value.Commit); Assert.Equal("main", result.Value.Branch);
    }

    [Fact]
    public async Task FileReaderResolveBaseWorkingBranchHeadWhenPresent()
    {
        var main = _fixture.Commit("main", ("README", "main")); var work = _fixture.Commit("work", ("README", "work")); Sync(main);
        var result = await _reader.ResolveBaseAsync(_project.Id, BranchName.Create("work").Value, default);
        Assert.True(result.IsSuccess); Assert.Equal(work, result.Value.Commit); Assert.Equal("work", result.Value.Branch);
    }

    [Fact]
    public async Task FileReaderResolveBaseNoCloneRepositoryNotSynced()
    {
        var sha = _fixture.Commit("main", ("README", "hello")); Sync(sha); _locator.Path = null;
        var result = await _reader.ResolveBaseAsync(_project.Id, null, default);
        Assert.Equal(ProjectErrors.RepositoryNotSynced, result.Error);
    }

    [Fact]
    public async Task FileReaderReadBlobAtCommitNotWorkingTree()
    {
        var sha = _fixture.Commit("main", ("README", "committed")); Sync(sha);
        var result = await _reader.ReadAsync(_project.Id, sha, ["README"], 100, default);
        Assert.Equal("committed", result.Value.Single().Content);
    }

    [Fact]
    public async Task FileReaderReadsTheBaseCommitFromThePreviousCloneAfterASync()
    {
        var sha = _fixture.Commit("main", ("README", "base")); Sync(sha);
        using var synced = new BareRepositoryFixture();
        var head = synced.Commit("main", ("README", "newer")); Sync(head);
        _locator.Path = synced.Path;
        Assert.Equal(ProjectErrors.RepositoryNotSynced, (await _reader.ReadAsync(_project.Id, sha, ["README"], 100, default)).Error);

        _locator.Previous = _fixture.Path;

        Assert.Equal("base", (await _reader.ReadAsync(_project.Id, sha, ["README"], 100, default)).Value.Single().Content);
        Assert.Equal("newer", (await _reader.ReadAsync(_project.Id, head, ["README"], 100, default)).Value.Single().Content);
        Assert.Equal(head, (await _reader.ResolveBaseAsync(_project.Id, null, default)).Value.Commit);
    }

    [Theory]
    [InlineData(".git/config")]
    [InlineData(".g\u200Cit/config")]
    [InlineData("a/.gi\u200Dt/hooks/x")]
    [InlineData("a\\.GIT .\\config")]
    [InlineData(".git::$INDEX_ALLOCATION/config")]
    [InlineData("GIT~1/config")]
    public void PathsThatLookLikeDotGitAreRefused(string path) => Assert.False(RepositoryFileReader.ValidPath(path));

    [Theory]
    [InlineData("docs/\u0645\u06CC\u200C\u062E\u0648\u0627\u0647\u0645.md")]
    [InlineData("\U0001F469\u200D\U0001F4BB/caf\u00E9.txt")]
    [InlineData(".gitignore")]
    public async Task FileReaderReadsOrdinaryNamesWithOtherUnicode(string path)
    {
        var sha = _fixture.Commit("main", (path, "hello")); Sync(sha);
        var result = await _reader.ReadAsync(_project.Id, sha, [path], 100, default);
        Assert.Equal((ReadStatus.Present, "hello"), (result.Value.Single().Status, result.Value.Single().Content));
    }

    [Fact]
    public async Task FileReaderReadMissingPathMissing()
    {
        var sha = _fixture.Commit("main", ("README", "hello")); Sync(sha);
        var result = await _reader.ReadAsync(_project.Id, sha, ["missing.txt"], 100, default);
        Assert.Equal(ReadStatus.Missing, result.Value.Single().Status);
    }

    [Fact]
    public async Task FileReaderReadOverSizeTooLarge()
    {
        var sha = _fixture.Commit("main", ("README", "12345")); Sync(sha);
        var result = await _reader.ReadAsync(_project.Id, sha, ["README"], 4, default);
        Assert.Equal(ReadStatus.TooLarge, result.Value.Single().Status);
    }

    [Fact]
    public async Task FileReaderReadBinaryBinary()
    {
        var sha = _fixture.Commit("main", ("data.txt", [0, 1, 2])); Sync(sha);
        var result = await _reader.ReadAsync(_project.Id, sha, ["data.txt"], 100, default);
        Assert.Equal(ReadStatus.Binary, result.Value.Single().Status);
    }

    [Fact]
    public async Task FileReaderReadExcludedSecretOrVendoredExcluded()
    {
        var sha = _fixture.Commit("main", ("secrets.pem", "secret"), ("vendor/lib.txt", "vendored")); Sync(sha);
        var result = await _reader.ReadAsync(_project.Id, sha, ["secrets.pem", "vendor/lib.txt"], 100, default);
        Assert.All(result.Value, file => Assert.Equal(ReadStatus.Excluded, file.Status));
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("C:\\outside")]
    [InlineData(".git/config")]
    public async Task FileReaderReadTraversalInvalid(string path)
    {
        var sha = _fixture.Commit("main", ("README", "hello")); Sync(sha);
        var result = await _reader.ReadAsync(_project.Id, sha, [path], 100, default);
        Assert.Equal(ReadStatus.Invalid, result.Value.Single().Status);
    }

    [Fact]
    public async Task FileReaderNeverWrites()
    {
        var sha = _fixture.Commit("main", ("README", "hello")); Sync(sha);
        string[] Before()
        {
            using var repo = new Repository(_fixture.Path);
            var headPath = Path.Combine(repo.Info.Path, "HEAD");
            var indexPath = Path.Combine(repo.Info.Path, "index");
            var head = File.ReadAllText(headPath);
            var index = File.Exists(indexPath) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(indexPath))) : "absent";
            return [$"HEAD:{head}", $"INDEX:{index}", .. repo.Refs.Select(r => $"{r.CanonicalName}:{r.TargetIdentifier}").Order(StringComparer.Ordinal)];
        }
        var before = Before();
        await _reader.ResolveBaseAsync(_project.Id, null, default);
        await _reader.ReadAsync(_project.Id, sha, ["README", "absent"], 100, default);
        Assert.Equal(before, Before());
    }

    private void Sync(string sha)
    {
        _project.MarkSyncStarted(_linkId, Now);
        _project.RecordSyncSucceeded(_linkId, CommitSha.Create(sha).Value, 1,
            [new RepositoryBranch(BranchName.Create("main").Value, CommitSha.Create(sha).Value, Now)], Now);
    }

    private sealed class Locator : IRepositoryCloneLocator
    {
        public string? Path { get; set; }
        public bool TryGetClonePath(ProjectId projectId, RepositoryLinkId linkId, [MaybeNullWhen(false)] out string path)
        { path = Path; return Path is not null; }
        public string? Previous { get; set; }
        public bool TryGetPreviousClonePath(ProjectId projectId, RepositoryLinkId linkId, [MaybeNullWhen(false)] out string path)
        { path = Previous; return Previous is not null; }
    }

    private sealed class FakeProjects(Project project) : IProjectRepository
    {
        public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default) => Task.FromResult(id == project.Id ? project : null);
        public Task AddAsync(Project project, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task UpdateAsync(Project project, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
