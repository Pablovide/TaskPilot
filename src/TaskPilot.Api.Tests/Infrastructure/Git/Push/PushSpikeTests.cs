using System.Buffers.Binary;
using System.Net;
using System.Text;
using LibGit2Sharp;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Infrastructure.Git;
using TaskPilot.Infrastructure.Git.Push;
using Xunit.Abstractions;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Push;

/// <summary>
/// The push spike (G0, ADR 0165): commits made on a depth-1 clone of the real store and pushed by LibGit2Sharp through the
/// receive-pack transport to a real <c>git http-backend</c> over HTTPS.
/// </summary>
public sealed class PushSpikeTests(ITestOutputHelper output) : IAsyncLifetime, IDisposable
{
    private const string Main = GitServerRepository.MainBranch;
    private const string Branch = "refs/heads/feature/agent";
    private const int BigFileSize = 2 * 1024 * 1024;

    private static readonly DateTimeOffset CommitTime = new(2026, 12, 27, 18, 30, 15, TimeSpan.FromHours(2));

    private readonly CloneStoreHarness harness = new();
    private GitHttpServer server = null!;
    private RepositoryCloneStore store = null!;
    private RepositorySyncTarget target = null!;

    public async Task InitializeAsync()
    {
        server = await GitHttpServer.StartAsync();
        // Four commits, and a file that does not compress, so that a pack with more than the change is easy to see.
        var big = new byte[BigFileSize];
        new Random(1).NextBytes(big);
        server.Repository.Commit(Main, "assets/big.bin", big);
        server.Repository.Commit(Main, "README.md", "one\n");
        server.Repository.Commit(Main, "README.md", "two\n");
        server.Repository.Commit(Main, "src/app.txt", "app\n");
        harness.Protector.Clear = GitHttpServer.Token;
        store = harness.Store(http: server.CreateHandler);
        target = harness.Target(url: GitHttpServer.Url, ciphertext: "cipher");
    }

    public async Task DisposeAsync() => await server.DisposeAsync();

    public void Dispose() => harness.Dispose();

    [Fact]
    public async Task ANewBranchIsPushedFromAShallowClone()
    {
        var clone = await SyncAsync();
        var parent = server.Repository.Head(Main)!;
        AssertShallow(clone, parent);

        var (result, commit) = await PushAsync(clone, parent, "src/new.txt");

        Assert.Equal(new GitPushResult(GitPushOutcome.Pushed, null), result);
        Assert.Equal(commit, server.Repository.Head(Branch));
        Assert.Equal(parent, server.Repository.Head(Branch + "^"));
        Assert.Equal("content of src/new.txt", server.Repository.Git("show", Branch + ":src/new.txt").Trim());
        Assert.Equal(parent, server.Repository.Head(Main));
        // One advertisement, challenged once, and one push; the token is in the header only.
        var push = server.Requests.Where(r => r.Operation is GitOperation.PushAdvertisement or GitOperation.Push).ToList();
        Assert.Equal([GitOperation.PushAdvertisement, GitOperation.PushAdvertisement, GitOperation.Push], push.Select(r => r.Operation));
        Assert.Null(push[0].Authorization);
        Assert.All(push, r => Assert.DoesNotContain(GitHttpServer.Token, r.PathAndQuery, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASecondCommitIsPushedToAnExistingBranch()
    {
        var first = await PushAsync(await SyncAsync(), server.Repository.Head(Main)!, "src/first.txt");
        Assert.Equal(GitPushOutcome.Pushed, first.Result.Outcome);
        var clone = await SyncAsync();
        AssertShallow(clone, first.Commit);

        var (result, commit) = await PushAsync(clone, first.Commit, "src/second.txt");

        Assert.Equal(new GitPushResult(GitPushOutcome.Pushed, first.Commit), result);
        Assert.Equal(commit, server.Repository.Head(Branch));
        Assert.Equal("6", server.Repository.Git("rev-list", "--count", Branch).Trim());
    }

    [Fact]
    public async Task ANonFastForwardPushIsRejected()
    {
        var clone = await SyncAsync();
        var parent = server.Repository.Head(Main)!;
        var moved = server.Repository.Commit(Branch, "src/other.txt", "someone else\n", parent);

        var (result, _) = await PushAsync(clone, parent, "src/new.txt");

        Assert.Equal(new GitPushResult(GitPushOutcome.Conflict, moved), result);
        Assert.Equal(moved, server.Repository.Head(Branch));
        Assert.DoesNotContain(server.Requests, r => r.Operation == GitOperation.Push);
    }

    [Fact]
    public async Task LibGit2RefusesANonFastForwardByItself()
    {
        var clone = await SyncAsync();
        var parent = server.Repository.Head(Main)!;
        server.Repository.Commit(Branch, "src/other.txt", "someone else\n", parent);

        using var workspace = Workspace(clone);
        var commit = Commit(workspace.Repository, parent, "src/new.txt");
        var error = PushDirectly(workspace, Session(parent, commit), new PushOptions(), $"{commit}:{Branch}");

        Assert.IsType<NonFastForwardException>(error);
        Assert.DoesNotContain(server.Requests, r => r.Operation == GitOperation.Push);
    }

    [Fact]
    public async Task ABranchThatMovesDuringThePushIsRefusedByTheServer()
    {
        var clone = await SyncAsync();
        var parent = server.Repository.Head(Main)!;
        server.Repository.Git("update-ref", Branch, parent);
        string? moved = null;
        server.Before(GitOperation.Push, () => moved = server.Repository.Commit(Branch, "src/other.txt", "someone else\n"));

        var (result, _) = await PushAsync(clone, parent, "src/new.txt");

        output.WriteLine("race: " + result);
        Assert.Equal(GitPushOutcome.Refused, result.Outcome);
        Assert.Equal(parent, result.RemoteHead);
        Assert.Equal(moved, server.Repository.Head(Branch));
    }

    [Fact]
    public async Task ABaseFromThePreviousCloneCanBePushed()
    {
        await SyncAsync();
        var parent = server.Repository.Head(Main)!;
        server.Repository.Commit(Main, "README.md", "three\n");
        var current = await SyncAsync();
        Assert.True(store.TryGetPreviousClonePath(target.ProjectId, target.RepositoryLinkId, out var previous));
        using (var repository = new Repository(current))
        {
            Assert.Null(repository.Lookup<Commit>(parent));
        }

        AssertShallow(previous, parent);

        var (result, commit) = await PushAsync(previous, parent, "src/new.txt");

        Assert.Equal(new GitPushResult(GitPushOutcome.Pushed, null), result);
        Assert.Equal(commit, server.Repository.Head(Branch));
        Assert.Equal(parent, server.Repository.Head(Branch + "^"));
        Assert.Equal("5", server.Repository.Git("rev-list", "--count", Branch).Trim());
    }

    [Fact]
    public async Task TheRemoteAcceptsTheObjectsWithFsck()
    {
        server.Repository.Configure("receive.fsckObjects", "true");
        var clone = await SyncAsync();

        var (result, commit) = await PushAsync(clone, server.Repository.Head(Main)!, "src/new.txt");

        Assert.Equal(GitPushOutcome.Pushed, result.Outcome);
        Assert.Equal(commit, server.Repository.Head(Branch));
        var (exit, report) = server.Repository.TryGit("fsck", "--full", "--strict", "--no-dangling");
        output.WriteLine($"fsck {exit}: {report}");
        Assert.Equal(0, exit);
        Assert.DoesNotContain("missing", report, StringComparison.Ordinal);
        Assert.DoesNotContain("error", report, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheHistoryBehindTheBaseIsIntactOnTheRemote()
    {
        var before = server.Repository.Git("rev-list", Main);
        var clone = await SyncAsync();

        var (_, commit) = await PushAsync(clone, server.Repository.Head(Main)!, "src/new.txt");

        Assert.Equal(commit + "\n" + before, server.Repository.Git("rev-list", Branch));
        Assert.Equal(before, server.Repository.Git("rev-list", Main));
        Assert.False(File.Exists(Path.Combine(server.Repository.Path, "shallow")));
        Assert.Equal("one", server.Repository.Git("show", Branch + "~3:README.md").Trim());
    }

    [Fact]
    public async Task AFetchSessionStillCannotPush()
    {
        var clone = await SyncAsync();
        var parent = server.Repository.Head(Main)!;
        using var workspace = Workspace(clone);
        var commit = Commit(workspace.Repository, parent, "src/new.txt");
        workspace.Repository.Network.Remotes.Add("https", GitHttpServer.Url);
        using var http = new HttpMessageInvoker(server.CreateHandler());
        var before = server.Requests.Count;

        foreach (var remote in new[] { "https", PushWorkspace.RemoteName })
        {
            GitFetchSession.Current = new GitFetchSession(http, long.MaxValue, CancellationToken.None);
            try
            {
                var error = Record.Exception(() => workspace.Repository.Network.Push(
                    workspace.Repository.Network.Remotes[remote], commit, Branch, new PushOptions { CredentialsProvider = Credentials }));
                output.WriteLine($"{remote}: {error?.GetType().Name}: {error?.Message}");
                Assert.NotNull(error);
            }
            finally
            {
                GitFetchSession.Current = null;
            }
        }

        Assert.Equal(before, server.Requests.Count);
        Assert.Null(server.Repository.Head(Branch));
    }

    [Fact]
    public async Task AReportedRefFailureIsSeenByTheCaller()
    {
        var clone = await SyncAsync();
        var parent = server.Repository.Head(Main)!;
        server.Repository.Protect(Branch, "protected by the test");

        var (result, commit) = await PushAsync(clone, parent, "src/new.txt");

        output.WriteLine("protected: " + result);
        Assert.Equal(GitPushOutcome.Refused, result.Outcome);
        Assert.Equal("hook declined", result.Refusal);
        Assert.Null(server.Repository.Head(Branch));

        // Without the callback the same answer looks like a success: Push returns and throws nothing.
        using var workspace = Workspace(clone);
        Assert.Equal(commit, Commit(workspace.Repository, parent, "src/new.txt"));
        Assert.Null(PushDirectly(workspace, Session(parent, commit), new PushOptions(), $"{commit}:{Branch}"));
        Assert.Null(server.Repository.Head(Branch));
    }

    [Fact]
    public async Task ACommandTheSessionDoesNotAllowIsNeverSent()
    {
        var clone = await SyncAsync();
        var parent = server.Repository.Head(Main)!;
        server.Repository.Git("update-ref", "refs/heads/old", parent);
        using var workspace = Workspace(clone);
        var commit = Commit(workspace.Repository, parent, "src/new.txt");
        var other = Commit(workspace.Repository, parent, "src/other.txt");

        foreach (var refSpecs in new[]
        {
            new[] { $"{commit}:{Main}" },
            [$"{commit}:refs/tags/v1"],
            [$"{other}:{Branch}"],
            [":refs/heads/old"],
            [$"{commit}:{Branch}", $"{commit}:refs/heads/second"],
        })
        {
            var session = Session(parent, commit);
            var error = PushDirectly(workspace, session, new PushOptions(), refSpecs);
            output.WriteLine($"{string.Join(' ', refSpecs)} -> {session.Failure}, {error?.GetType().Name}");
            Assert.NotNull(error);
            Assert.Equal(GitPushFailure.NotAllowed, session.Failure);
        }

        Assert.DoesNotContain(server.Requests, r => r.Operation == GitOperation.Push);
    }

    [Fact]
    public async Task ACommitThatIsAlreadyAtTheHeadIsNotSentAgain()
    {
        var clone = await SyncAsync();
        var parent = server.Repository.Head(Main)!;
        var first = await PushAsync(clone, parent, "src/new.txt");

        var second = await PushAsync(clone, parent, "src/new.txt");

        Assert.Equal(first.Commit, second.Commit);
        Assert.Equal(new GitPushResult(GitPushOutcome.AlreadyPushed, first.Commit), second.Result);
        Assert.Single(server.Requests, r => r.Operation == GitOperation.Push);
    }

    [Fact]
    public async Task ThePackHasOnlyTheNewObjectsWhenTheBaseIsATip()
    {
        var clone = await SyncAsync();

        var (_, commit) = await PushAsync(clone, server.Repository.Head(Main)!, "src/new.txt");

        var (count, size) = DescribePack("base is a tip");
        // The commit, the root tree, the src tree and the blob.
        Assert.Equal(4, count);
        Assert.InRange(size, 1, 4096);
        Assert.Equal(commit, server.Repository.Head(Branch));
    }

    [Fact]
    public async Task ThePackHasOnlyTheNewObjectsWhenTheBaseIsNoTip()
    {
        var clone = await SyncAsync();
        var parent = server.Repository.Head(Main)!;
        server.Repository.Commit(Main, "README.md", "three\n");

        var (result, commit) = await PushAsync(clone, parent, "src/new.txt");

        Assert.Equal(new GitPushResult(GitPushOutcome.Pushed, null), result);
        Assert.Equal(commit, server.Repository.Head(Branch));
        var (count, size) = DescribePack("base is no tip");
        // Without the ".have" line of the transport: 11 objects and more than the 2 MB of the big file.
        Assert.Equal(4, count);
        Assert.InRange(size, 1, 4096);
    }

    [Fact]
    public async Task ABaseThatTheRemoteHasLostIsRefused()
    {
        var clone = await SyncAsync();
        var parent = server.Repository.Head(Main)!;
        server.Repository.Commit(Main, "README.md", "rewritten\n", server.Repository.Head(Main + "~2"));
        server.Repository.Git("prune", "--expire=now");
        Assert.Null(server.Repository.Head(parent + "^{commit}"));

        var (result, _) = await PushAsync(clone, parent, "src/new.txt");

        output.WriteLine("lost base: " + result);
        Assert.Equal(GitPushOutcome.Refused, result.Outcome);
        Assert.Null(server.Repository.Head(Branch));
    }

    [Fact]
    public async Task TheCommitIdIsTheSameInTwoClones()
    {
        var parent = server.Repository.Head(Main)!;
        var first = await SyncAsync();
        // Another project: a sync deletes the clones of the other links of its own.
        using var other = new CloneStoreHarness();
        other.Protector.Clear = GitHttpServer.Token;
        var otherStore = other.Store(http: server.CreateHandler);
        var otherTarget = other.Target(url: GitHttpServer.Url, ciphertext: "cipher");
        Assert.True((await otherStore.SyncAsync(otherTarget, CancellationToken.None)).IsSuccess);
        Assert.True(otherStore.TryGetClonePath(otherTarget.ProjectId, otherTarget.RepositoryLinkId, out var second));
        Assert.NotEqual(first, second);

        using var one = Workspace(first);
        using var two = Workspace(second);
        var commit = Commit(one.Repository, parent, "src/new.txt");

        Assert.Equal(commit, Commit(two.Repository, parent, "src/new.txt"));
        // Fractions of a second are not part of a commit; the offset is.
        Assert.Equal(commit, Commit(two.Repository, parent, "src/new.txt", CommitTime.AddMilliseconds(400)));
        Assert.NotEqual(commit, Commit(two.Repository, parent, "src/new.txt", CommitTime.ToUniversalTime()));
    }

    [Fact]
    public async Task APushLeavesTheSharedCloneAsItWas()
    {
        var clone = await SyncAsync();
        var before = Files(clone);

        var (result, commit) = await PushAsync(clone, server.Repository.Head(Main)!, "src/new.txt");

        Assert.Equal(GitPushOutcome.Pushed, result.Outcome);
        Assert.Equal(before, Files(clone));
        using var repository = new Repository(clone);
        Assert.Null(repository.Lookup<Commit>(commit));

        static List<(string, long, DateTime)> Files(string path) =>
            [.. new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories)
                .Select(f => (f.FullName, f.Length, f.LastWriteTimeUtc)).OrderBy(f => f.FullName, StringComparer.Ordinal)];
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, nameof(GitPushFailure.AuthenticationFailed))]
    [InlineData(HttpStatusCode.Forbidden, nameof(GitPushFailure.PermissionDenied))]
    [InlineData(HttpStatusCode.Found, nameof(GitPushFailure.NetworkError))]
    public async Task ARefusedAdvertisementHasAReason(HttpStatusCode status, string expected)
    {
        var clone = await SyncAsync();
        server.Refuse(GitOperation.PushAdvertisement, status, "/other.git/info/refs?service=git-receive-pack");

        var (result, _) = await PushAsync(clone, server.Repository.Head(Main)!, "src/new.txt");

        Assert.Equal(expected, result.Failure.ToString());
        Assert.Equal(2, server.Requests.Count(r => r.Operation == GitOperation.PushAdvertisement));
    }

    [Fact]
    public async Task APushThatTakesTooLongStops()
    {
        var clone = await SyncAsync();
        server.Delay(GitOperation.Push, TimeSpan.FromMinutes(1));
        using var timeout = new CancellationTokenSource();

        var push = PushAsync(clone, server.Repository.Head(Main)!, "src/new.txt", timeout.Token);
        while (!push.IsCompleted && !server.Requests.Any(r => r.Operation == GitOperation.Push))
        {
            await Task.Delay(20);
        }

        await timeout.CancelAsync();

        Assert.Equal(GitPushFailure.TimedOut, (await push.WaitAsync(TimeSpan.FromSeconds(30))).Result.Failure);
        Assert.Contains(server.Requests, r => r.Operation == GitOperation.Push);
        Assert.Null(server.Repository.Head(Branch));
    }

    private static UsernamePasswordCredentials Credentials(string url, string user, SupportedCredentialTypes types) =>
        new() { Username = GitHttpServer.UserName, Password = GitHttpServer.Token };

    private async Task<string> SyncAsync()
    {
        var result = await store.SyncAsync(target, CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        Assert.True(store.TryGetClonePath(target.ProjectId, target.RepositoryLinkId, out var path));
        return path;
    }

    /// <summary>The clone has the commit without the history behind it.</summary>
    private void AssertShallow(string clone, string commit)
    {
        using var repository = new Repository(clone);
        Assert.True(repository.Info.IsShallow);
        Assert.Contains(commit, File.ReadAllText(Path.Combine(clone, "shallow")), StringComparison.Ordinal);
        Assert.NotNull(repository.Lookup<Commit>(commit));
        var history = server.Repository.Git("rev-list", commit).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.True(history.Length >= 4);
        Assert.Null(repository.Lookup(history[^1]));
        Assert.Null(repository.Lookup(history[^2]));
    }

    private PushWorkspace Workspace(string clone) =>
        PushWorkspace.Create(Path.Combine(harness.ClonesRoot, "push-" + Guid.NewGuid().ToString("N")), clone);

    /// <summary>What the writer will do: one new file on the tree of the base commit.</summary>
    private static string Commit(Repository repository, string parent, string file, DateTimeOffset? time = null)
    {
        var baseCommit = repository.Lookup<Commit>(parent);
        var blob = repository.ObjectDatabase.CreateBlob(new MemoryStream(Encoding.UTF8.GetBytes($"content of {file}\n")));
        var tree = repository.ObjectDatabase.CreateTree(TreeDefinition.From(baseCommit).Add(file, blob, Mode.NonExecutableFile));
        var author = new Signature("TaskPilot Agent", "agent@taskpilot.invalid", time ?? CommitTime);
        return repository.ObjectDatabase
            .CreateCommit(author, author, "TP-1: Add a file\n", tree, [baseCommit], prettifyMessage: false).Sha;
    }

    private GitPushSession Session(string parent, string commit, CancellationToken cancellationToken = default) =>
        new(
            new HttpMessageInvoker(server.CreateHandler()),
            new GitPushTarget(new Uri(GitHttpServer.Url), Branch, parent, commit),
            100 * 1024 * 1024,
            cancellationToken);

    private async Task<(GitPushResult Result, string Commit)> PushAsync(
        string clone, string parent, string file, CancellationToken cancellationToken = default)
    {
        using var workspace = Workspace(clone);
        var commit = Commit(workspace.Repository, parent, file);
        var session = Session(parent, commit, cancellationToken);
        using var http = session.Http;
        return (await GitPushRunner.PushAsync(workspace, session, Credentials), commit);
    }

    /// <summary>A caller that skips the runner and its checks.</summary>
    private static Exception? PushDirectly(PushWorkspace workspace, GitPushSession session, PushOptions options, params string[] refSpecs)
    {
        using var http = session.Http;
        GitPushSession.Current = session;
        try
        {
            options.CredentialsProvider = Credentials;
            return Record.Exception(() => workspace.Repository.Network.Push(
                workspace.Repository.Network.Remotes[PushWorkspace.RemoteName], refSpecs, options));
        }
        finally
        {
            GitPushSession.Current = null;
        }
    }

    /// <summary>Object count and bytes of the last pack; git reads it without the base, so it is not a thin pack.</summary>
    private (int Count, int Size) DescribePack(string title)
    {
        var body = server.Requests.Last(r => r.Operation == GitOperation.Push).Body;
        var start = body.AsSpan().IndexOf("0000PACK"u8) + 4;
        var pack = body[start..];
        var file = Path.Combine(server.Repository.Root, "sent.pack");
        File.WriteAllBytes(file, pack);
        server.Repository.Git("index-pack", file);
        output.WriteLine($"{title}: {pack.Length} bytes\ncommand: {Encoding.ASCII.GetString(body, 0, start).Replace('\0', '|')}");
        output.WriteLine(server.Repository.Git("verify-pack", "-v", file));
        return (BinaryPrimitives.ReadInt32BigEndian(pack.AsSpan(8)), pack.Length);
    }
}
