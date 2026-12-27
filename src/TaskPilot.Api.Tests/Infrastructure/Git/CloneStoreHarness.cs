using System.Net;
using LibGit2Sharp;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Infrastructure.Git;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace TaskPilot.Api.Tests.Infrastructure.Git;

/// <summary>A temp folder that is removed afterwards, read-only git files included.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder() => Directory.CreateDirectory(Path);

    public string Path { get; } =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "taskpilot-git-tests", Guid.NewGuid().ToString("N"));

    public void Dispose() => CloneDirectory.Delete(Path);
}

/// <summary>A repository on disk, made with LibGit2Sharp, that tests clone through the file path seam.</summary>
internal sealed class SourceRepository : IDisposable
{
    private readonly TempFolder folder = new();
    private DateTimeOffset when = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public SourceRepository()
    {
        Repository.Init(Path);
        using var repository = Open();
        repository.Refs.UpdateTarget("HEAD", "refs/heads/main");
    }

    public string Path => folder.Path;

    public Repository Open() => new(Path);

    public void Write(string file, byte[] content)
    {
        var full = System.IO.Path.Combine(Path, file);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
    }

    public void Write(string file, string content) => Write(file, System.Text.Encoding.UTF8.GetBytes(content));

    /// <summary>Commits everything in the working folder on the current branch, a minute after the previous commit.</summary>
    public string Commit(string message)
    {
        using var repository = Open();
        Commands.Stage(repository, "*");
        when = when.AddMinutes(1);
        var author = new Signature("Test", "test@example.invalid", when);
        return repository.Commit(message, author, author, new CommitOptions { AllowEmptyCommit = true }).Sha;
    }

    public void Checkout(string branch, bool create = false)
    {
        using var repository = Open();
        Commands.Checkout(repository, create ? repository.CreateBranch(branch) : repository.Branches[branch]);
    }

    /// <summary>main with a README, nested folders, a binary, a .env and node_modules; develop and feature/search ahead.</summary>
    public static SourceRepository WithBranches()
    {
        var source = new SourceRepository();
        source.Write("README.md", "# Sample\n");
        source.Write("src/app/Search/SearchService.cs", "class SearchService {}\n");
        source.Write("assets/logo.bin", [0, 1, 2, 3, 0, 255]);
        source.Write(".env", "FAKE_SETTING=not-a-secret\n");
        source.Write("node_modules/pkg/index.js", "module.exports = 1;\n");
        source.Commit("initial");
        source.Checkout("develop", create: true);
        source.Write("src/develop.txt", "develop\n");
        source.Commit("develop work");
        source.Checkout("feature/search", create: true);
        source.Write("src/search.txt", "search\n");
        source.Commit("search work");
        source.Checkout("main");
        return source;
    }

    public void Dispose() => folder.Dispose();
}

internal sealed class FakeSecretProtector : ISecretProtector
{
    public int Unprotected { get; private set; }

    public string? Clear { get; set; }

    public Result<EncryptedSecret> Protect(string plaintext) => throw new NotSupportedException();

    public Result<string> Unprotect(EncryptedSecret secret)
    {
        Unprotected++;
        return Clear is null
            ? Result.Failure<string>(DomainError.Failure("Test.CannotDecrypt", "cannot decrypt"))
            : Result.Success(Clear);
    }
}

internal sealed class FakeResolver : IHostAddressResolver
{
    public Func<string, IReadOnlyList<IPAddress>> Answer { get; set; } = _ => [IPAddress.Parse("93.184.216.34")];

    public List<string> Asked { get; } = [];

    public Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        Asked.Add(host);
        return Task.FromResult(Answer(host));
    }
}

/// <summary>Every formatted log line, with the text of any attached exception.</summary>
internal sealed class RecordingLogger<T> : ILogger<T>
{
    public List<string> Lines { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (Lines)
        {
            Lines.Add(formatter(state, exception) + exception);
        }
    }
}

internal sealed class CloneStoreHarness : IDisposable
{
    private readonly TempFolder root = new();

    public string ClonesRoot => root.Path;

    public FakeSecretProtector Protector { get; } = new();

    public FakeResolver Resolver { get; } = new();

    public RecordingLogger<RepositoryCloneStore> Logger { get; } = new();

    public ProjectId ProjectId { get; } = ProjectId.New();

    public RepositoryCloneStore Store(
        int maxSizeMB = 100, int timeoutSeconds = 60, Func<HttpMessageHandler>? http = null)
    {
        var options = Options.Create(new GitOptions
        {
            ClonesRoot = ClonesRoot,
            MaxRepositorySizeMB = maxSizeMB,
            SyncTimeoutSeconds = timeoutSeconds,
        });
        return new RepositoryCloneStore(options, Protector, Connections(http), Logger);
    }

    /// <summary>The product's connections over <see cref="Resolver"/>, or a handler that answers without the network.</summary>
    public IGitHostConnections Connections(Func<HttpMessageHandler>? http = null) =>
        http is null ? new GitHostConnections(Resolver, GitTestHosts.None) : new FakeConnections(http);

    private sealed class FakeConnections(Func<HttpMessageHandler> http) : IGitHostConnections
    {
        public HttpMessageHandler CreateHandler() => http();

        public GitHostApi? FindTestApi(RepositoryUrl repository) => null;
    }

    public RepositorySyncTarget Target(
        RepositoryLinkId? linkId = null,
        string url = "https://git.example.com/org/repo.git",
        string branch = "main",
        string? ciphertext = null) =>
        new(
            ProjectId,
            linkId ?? RepositoryLinkId.New(),
            RepositoryUrl.Create(url).Value,
            BranchName.Create(branch).Value,
            ciphertext is null ? null : EncryptedSecret.Create(ciphertext).Value);

    public string PathOf(RepositorySyncTarget target) => Path.Combine(
        ClonesRoot, target.ProjectId.Value.ToString("D"), target.RepositoryLinkId.Value.ToString("D"));

    public static RepositorySyncFailure FailureOf(Result<RepositorySyncOutcome> result)
    {
        Assert.True(result.IsFailure);
        Assert.True(RepositorySyncFailures.TryGetFailure(result.Error, out var failure));
        return failure;
    }

    public void Dispose() => root.Dispose();
}
