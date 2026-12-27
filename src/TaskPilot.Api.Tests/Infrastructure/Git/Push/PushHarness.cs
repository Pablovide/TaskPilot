using System.Text;
using LibGit2Sharp;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Infrastructure.Git;
using TaskPilot.Infrastructure.Git.Push;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Push;

/// <summary>A <see cref="GitHttpServer"/> with a small repository, its clone in the real store, and writers over both.</summary>
internal sealed class PushHarness : IAsyncDisposable
{
    public const string Main = GitServerRepository.MainBranch;
    public const string BranchName = "feature/tp-1";
    public const string AgentRef = "refs/heads/" + BranchName;

    public static readonly DateTimeOffset CommittedAt = new(2026, 12, 27, 20, 30, 15, TimeSpan.FromHours(2));

    private PushHarness(GitHttpServer server)
    {
        Server = server;
        Clones.Protector.Clear = GitHttpServer.Token;
        Store = Clones.Store(http: server.CreateHandler);
        SyncTarget = Clones.Target(url: GitHttpServer.Url, ciphertext: "cipher");
    }

    public GitHttpServer Server { get; }

    public GitServerRepository Remote => Server.Repository;

    public CloneStoreHarness Clones { get; } = new();

    public RepositoryCloneStore Store { get; }

    public RepositorySyncTarget SyncTarget { get; }

    public RecordingLogger<RepositoryWriter> Log { get; } = new();

    /// <summary>The ids handed to the callback of <see cref="PushAsync"/>.</summary>
    public List<string> Saved { get; } = [];

    /// <summary>What the last sync cloned: the head of main.</summary>
    public CommitSha Base { get; private set; } = null!;

    public string WorkspacePath => Clones.PathOf(SyncTarget) + ".push";

    public static async Task<PushHarness> StartAsync(Action<GitServerRepository>? seed = null)
    {
        var harness = new PushHarness(await GitHttpServer.StartAsync());
        harness.Remote.Commit(Main, "README.md", "one\n");
        harness.Remote.Commit(Main, "README.md", "two\n");
        harness.Remote.Commit(Main, "src/app.txt", "app\n");
        seed?.Invoke(harness.Remote);
        await harness.SyncAsync();
        return harness;
    }

    /// <summary>The default branch that the last sync read from the remote.</summary>
    public Domain.Common.ValueObjects.BranchName? RemoteDefault { get; private set; }

    public async Task SyncAsync()
    {
        var result = await Store.SyncAsync(SyncTarget, CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        Base = result.Value.HeadCommit;
        RemoteDefault = result.Value.RemoteDefaultBranch;
    }

    public RepositoryWriter Writer(IGitHostConnections? connections = null, int timeoutSeconds = 60, string? email = null) => new(
        Store,
        connections ?? Clones.Connections(Server.CreateHandler),
        new RepositoryUrlPolicy(Options.Create(new GitOptions { AllowedHosts = GitHttpServer.Host })),
        Clones.Protector,
        Options.Create(new GitOptions
        {
            ClonesRoot = Clones.ClonesRoot,
            PushTimeoutSeconds = timeoutSeconds,
            CommitEmail = email ?? GitOptions.DefaultCommitEmail,
        }),
        Log)
    {
        RetryDelay = TimeSpan.FromMilliseconds(10),
    };

    public RepositoryPushTarget Target(string branch = BranchName, string url = GitHttpServer.Url) => new(
        SyncTarget.ProjectId,
        SyncTarget.RepositoryLinkId,
        RepositoryUrl.Create(url).Value,
        SyncTarget.DefaultBranch,
        SyncTarget.Credential!,
        Domain.Common.ValueObjects.BranchName.Create(branch).Value);

    public RepositoryPushRequest Request(params DeliveryChange[] changes) => new(
        Target(),
        Base,
        changes.Length > 0 ? changes : [Create("src/new.txt", "new\n")],
        CommitSubject.Create("TP-1", "Add a file").Value,
        AgentRunId.From(Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e")),
        "qwen2.5:3b",
        CommittedAt);

    public Task<Result<CommitSha>> PushAsync(
        RepositoryPushRequest? request = null, RepositoryWriter? writer = null, CancellationToken cancellationToken = default) =>
        (writer ?? Writer()).PushAsync(request ?? Request(), Save, cancellationToken);

    public Task Save(CommitSha commit, CancellationToken cancellationToken)
    {
        Saved.Add(commit.Value);
        return Task.CompletedTask;
    }

    public int Count(GitOperation operation) => Server.Requests.Count(r => r.Operation == operation);

    /// <summary>A file of the remote, byte for byte.</summary>
    public byte[] Bytes(string file, string reference = AgentRef)
    {
        using var repository = new Repository(Remote.Path);
        using var content = new MemoryStream();
        ((Blob)((Commit)repository.Refs[reference].ResolveToDirectReference().Target)[file].Target).GetContentStream().CopyTo(content);
        return content.ToArray();
    }

    public static DeliveryChange Create(string path, string text) => new(path, EditKind.Create, null, text);

    public static DeliveryChange Modify(string path, string from, string to) => new(path, EditKind.Modify, from, to);

    public static DeliveryChange Delete(string path, string text) => new(path, EditKind.Delete, text, null);

    public static void AssertFailure<T>(AgentDeliveryFailure expected, Result<T> result)
    {
        Assert.True(result.IsFailure);
        Assert.True(AgentDeliveryFailures.TryGetFailure(result.Error, out var failure));
        Assert.Equal(expected, failure);
    }

    public static string AssertPushed(Result<CommitSha> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value.Value;
    }

    /// <summary>A receive-pack answer that refuses <see cref="AgentRef"/> with this text.</summary>
    public static byte[] RefusalReport(string text)
    {
        var report = Line("unpack ok\n") + Line($"ng {AgentRef} {text}\n") + "0000";
        return Encoding.ASCII.GetBytes(Line("\u0001" + report) + "0000");

        static string Line(string value) => (value.Length + 4).ToString("x4", System.Globalization.CultureInfo.InvariantCulture) + value;
    }

    public async ValueTask DisposeAsync()
    {
        await Server.DisposeAsync();
        Clones.Dispose();
    }
}
