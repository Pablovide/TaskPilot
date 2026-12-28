using System.Net;
using System.Text;
using LibGit2Sharp;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Git;
using static TaskPilot.Api.Tests.Infrastructure.Git.Push.PushHarness;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Push;

/// <summary>The writer against a real <c>git http-backend</c> over HTTPS on loopback (G4, G6).</summary>
public sealed class RepositoryWriterTests : IAsyncLifetime
{
    private PushHarness harness = null!;

    public async Task InitializeAsync() => harness = await PushHarness.StartAsync(remote =>
    {
        remote.Commit(Main, "docs/only.txt", "only\n");
        remote.Commit(Main, "crlf.txt", "a\r\nb\r\n");
        remote.Commit(Main, "bom.txt", [0xEF, 0xBB, 0xBF, (byte)'x', (byte)'\n']);
        remote.Commit(Main, (repository, tree) =>
        {
            Blob Text(string text) => repository.ObjectDatabase.CreateBlob(new MemoryStream(Encoding.UTF8.GetBytes(text)));
            tree.Add("run.sh", Text("#!/bin/sh\n"), Mode.ExecutableFile);
            tree.Add("tools/other.sh", Text("#!/bin/sh\n"), Mode.ExecutableFile);
            tree.Add("tools/plain.txt", Text("plain\n"), Mode.NonExecutableFile);
            tree.Add("link", Text("src"), Mode.SymbolicLink);
            tree.AddGitLink("module", new ObjectId(new string('1', 40)));
        });
    });

    public async Task DisposeAsync() => await harness.DisposeAsync();

    private string ModeOf(string file) => harness.Remote.Git("ls-tree", AgentRef, "--", file).Split(' ')[0];

    private void AssertNothingPushed()
    {
        Assert.Equal(0, harness.Count(GitOperation.Push));
        Assert.Null(harness.Remote.Head(AgentRef));
    }

    [Fact]
    public async Task PushCreatesANewBranch()
    {
        var commit = AssertPushed(await harness.PushAsync());

        Assert.Equal(commit, harness.Remote.Head(AgentRef));
        Assert.Equal(harness.Base.Value, harness.Remote.Head(AgentRef + "^"));
        Assert.Equal(harness.Base.Value, harness.Remote.Head(Main));
        Assert.Equal("new\n", Encoding.UTF8.GetString(harness.Bytes("src/new.txt")));
        Assert.Equal("src/new.txt", harness.Remote.Git("diff", "--name-only", Main, AgentRef).Trim());
        Assert.Equal(0, harness.Remote.TryGit("fsck", "--full", "--strict").Exit);
        Assert.False(Directory.Exists(harness.WorkspacePath));
    }

    [Fact]
    public async Task PushAddsACommitToAnExistingBranch()
    {
        var first = AssertPushed(await harness.PushAsync());
        await harness.SyncAsync();

        var request = harness.Request(Modify("src/new.txt", "new\n", "newer\n")) with { BaseCommit = CommitSha.Create(first).Value };
        var second = AssertPushed(await harness.PushAsync(request));

        Assert.Equal(second, harness.Remote.Head(AgentRef));
        Assert.Equal(first, harness.Remote.Head(AgentRef + "^"));
        Assert.Equal("newer\n", Encoding.UTF8.GetString(harness.Bytes("src/new.txt")));
    }

    [Fact]
    public async Task AMovedBranchIsAConflict()
    {
        var moved = harness.Remote.Commit(AgentRef, "other.txt", "someone else\n", harness.Base.Value);

        AssertFailure(AgentDeliveryFailure.BranchMoved, await harness.PushAsync());

        Assert.Equal(moved, harness.Remote.Head(AgentRef));
        Assert.Equal(0, harness.Count(GitOperation.Push));
    }

    [Fact]
    public async Task ARaceDuringThePushIsAConflict()
    {
        string? moved = null;
        harness.Server.Before(
            GitOperation.Push, () => moved = harness.Remote.Commit(AgentRef, "other.txt", "someone else\n", harness.Base.Value));

        AssertFailure(AgentDeliveryFailure.BranchMoved, await harness.PushAsync());

        Assert.Equal(moved, harness.Remote.Head(AgentRef));
        Assert.Equal(1, harness.Count(GitOperation.Push));
    }

    [Fact]
    public async Task AProtectedBranchIsPushRejected()
    {
        harness.Remote.Protect(AgentRef, "protected by the test");

        AssertFailure(AgentDeliveryFailure.PushRejected, await harness.PushAsync());

        Assert.Null(harness.Remote.Head(AgentRef));
        Assert.Equal(1, harness.Count(GitOperation.Push));
    }

    [Fact]
    public async Task ACrashAfterThePushDoesNotCreateASecondCommit()
    {
        var first = AssertPushed(await harness.PushAsync());

        // The next attempt of another process, which knows only what is stored.
        Assert.Equal(first, AssertPushed(await harness.PushAsync()));
        Assert.Equal(1, harness.Count(GitOperation.Push));

        // It can also ask for the head first (C15), without any clone.
        await harness.Store.DeleteAsync(harness.SyncTarget.ProjectId, harness.SyncTarget.RepositoryLinkId, CancellationToken.None);
        var head = await harness.Writer().ReadHeadAsync(harness.Target(), CancellationToken.None);
        Assert.Equal(first, head.Value.Commit?.Value);
        Assert.Equal(harness.Base.Value, harness.Remote.Head(AgentRef + "^"));
        Assert.Equal(1, harness.Count(GitOperation.Push));
    }

    [Fact]
    public async Task ALostAnswerIsFoundAtTheHead()
    {
        harness.Server.LoseAnswer(GitOperation.Push);

        var commit = AssertPushed(await harness.PushAsync());

        Assert.Equal(commit, harness.Remote.Head(AgentRef));
        Assert.Equal(1, harness.Count(GitOperation.Push));
    }

    [Fact]
    public async Task AMissingBranchHasNoHead()
    {
        var head = await harness.Writer().ReadHeadAsync(harness.Target(), CancellationToken.None);

        Assert.True(head.IsSuccess);
        Assert.False(head.Value.Exists);
        Assert.False(Directory.Exists(harness.WorkspacePath));
        AssertNothingPushed();
    }

    [Fact]
    public async Task TheCommitIdIsSavedBeforeThePush()
    {
        string? saved = null;
        var requests = -1;

        var result = await harness.Writer().PushAsync(
            harness.Request(),
            async (commit, token) =>
            {
                var before = harness.Server.Requests.Count;
                await Task.Delay(100, token);
                saved = commit.Value;
                // Nothing went out while the save was running, not even the question for the head.
                requests = harness.Server.Requests.Count - before + harness.Count(GitOperation.PushAdvertisement);
            },
            CancellationToken.None);

        Assert.Equal(AssertPushed(result), saved);
        Assert.Equal(0, requests);
    }

    [Fact]
    public async Task AFailedSaveOfTheIdPushesNothing()
    {
        var error = await Assert.ThrowsAsync<TimeZoneNotFoundException>(() => harness.Writer().PushAsync(
            harness.Request(), (_, _) => throw new TimeZoneNotFoundException("the save failed"), CancellationToken.None));

        Assert.Equal("the save failed", error.Message);
        Assert.Equal(0, harness.Count(GitOperation.PushAdvertisement));
        AssertNothingPushed();
        Assert.False(Directory.Exists(harness.WorkspacePath));
        // The link is free again.
        await harness.SyncAsync().WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task TheCommitIdIsDeterministic()
    {
        var first = AssertPushed(await harness.PushAsync());
        harness.Remote.Git("update-ref", "-d", AgentRef);
        await harness.SyncAsync();

        // Another clone, the same instant in another offset and with a fraction.
        var again = harness.Request() with { CommittedAt = CommittedAt.ToOffset(TimeSpan.FromHours(-5)).AddMilliseconds(300) };
        Assert.Equal(first, AssertPushed(await harness.PushAsync(again)));

        Assert.Equal([first, first], harness.Saved);
        Assert.Equal("2026-12-27T18:30:15+00:00", harness.Remote.Git("log", "-1", "--format=%cI", AgentRef).Trim().Replace("Z", "+00:00", StringComparison.Ordinal));
        Assert.Equal(harness.Remote.Git("log", "-1", "--format=%cI", AgentRef), harness.Remote.Git("log", "-1", "--format=%aI", AgentRef));
    }

    [Fact]
    public async Task FileModesAreKept()
    {
        AssertPushed(await harness.PushAsync(harness.Request(
            Modify("run.sh", "#!/bin/sh\n", "#!/bin/sh\nexit 0\n"),
            Modify("tools/plain.txt", "plain\n", "changed\n"),
            Create("tools/new.sh", "#!/bin/sh\n"))));

        Assert.Equal("100755", ModeOf("run.sh"));
        Assert.Equal("100644", ModeOf("tools/plain.txt"));
        Assert.Equal("100644", ModeOf("tools/new.sh"));
        // The neighbours of a change, in the trees that were written again.
        Assert.Equal("100755", ModeOf("tools/other.sh"));
        Assert.Equal("120000", ModeOf("link"));
        Assert.Equal("160000", ModeOf("module"));
        Assert.Equal(
            ["run.sh", "tools/new.sh", "tools/plain.txt"],
            harness.Remote.Git("diff", "--name-only", Main, AgentRef).Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public async Task CrlfIsKept()
    {
        AssertPushed(await harness.PushAsync(harness.Request(
            Modify("crlf.txt", "a\r\nb\r\n", "a\r\nc\r\n"), Create("mixed.txt", "x\r\ny\nz"))));

        Assert.Equal("a\r\nc\r\n"u8.ToArray(), harness.Bytes("crlf.txt"));
        Assert.Equal("x\r\ny\nz"u8.ToArray(), harness.Bytes("mixed.txt"));
    }

    [Fact]
    public async Task AByteOrderMarkIsKeptOrRefused()
    {
        // A text that lost the mark would remove it from the file without anybody having seen that.
        AssertFailure(AgentDeliveryFailure.PatchMismatch, await harness.PushAsync(harness.Request(Modify("bom.txt", "x\n", "y\n"))));
        AssertNothingPushed();

        AssertPushed(await harness.PushAsync(harness.Request(Modify("bom.txt", "\uFEFFx\n", "\uFEFFy\n"))));
        Assert.Equal([0xEF, 0xBB, 0xBF, (byte)'y', (byte)'\n'], harness.Bytes("bom.txt"));
    }

    [Fact]
    public async Task FilesAreCreatedAndDeleted()
    {
        AssertPushed(await harness.PushAsync(harness.Request(
            Create("deep/er/new.txt", "new\n"), Delete("docs/only.txt", "only\n"), Delete("README.md", "two\n"))));

        var paths = harness.Remote.Git("ls-tree", "-r", "-t", "--name-only", AgentRef).Split('\n');
        Assert.Contains("deep/er/new.txt", paths);
        Assert.DoesNotContain("README.md", paths);
        // The folder went with its last file.
        Assert.DoesNotContain("docs", paths);
        Assert.Contains("src/app.txt", paths);
    }

    [Theory]
    [InlineData("link/new.txt")]
    [InlineData("module/new.txt")]
    [InlineData("README.md/new.txt")]
    public async Task APathThroughASymlinkIsRefused(string path)
    {
        AssertFailure(AgentDeliveryFailure.PatchMismatch, await harness.PushAsync(harness.Request(Create(path, "x\n"))));

        AssertNothingPushed();
        Assert.Empty(harness.Saved);
    }

    [Fact]
    public async Task TheBaseMayBeOnlyInThePreviousClone()
    {
        var request = harness.Request();
        harness.Remote.Commit(Main, "README.md", "three\n");
        await harness.SyncAsync();
        Assert.NotEqual(request.BaseCommit, harness.Base);

        var commit = AssertPushed(await harness.PushAsync(request));

        Assert.Equal(commit, harness.Remote.Head(AgentRef));
        Assert.Equal(request.BaseCommit.Value, harness.Remote.Head(AgentRef + "^"));
    }

    [Fact]
    public async Task AGoneBaseIsReported()
    {
        var request = harness.Request();
        for (var i = 0; i < 2; i++)
        {
            harness.Remote.Commit(Main, "README.md", $"again {i}\n");
            await harness.SyncAsync();
        }

        AssertFailure(AgentDeliveryFailure.BaseNotAvailable, await harness.PushAsync(request));

        AssertNothingPushed();
        Assert.Empty(harness.Saved);
    }

    [Theory]
    [InlineData("other text")]
    [InlineData("create over a file")]
    [InlineData("modify a missing file")]
    [InlineData("delete other text")]
    [InlineData("modify a link")]
    [InlineData("delete a submodule")]
    [InlineData("twice the same path")]
    [InlineData("a file and a file below it")]
    [InlineData("outside the repository")]
    [InlineData("git metadata")]
    [InlineData("half a character")]
    [InlineData("nothing")]
    public async Task APatchMismatchPushesNothing(string kind)
    {
        DeliveryChange[] changes = kind switch
        {
            "other text" => [Modify("README.md", "one\n", "three\n")],
            "create over a file" => [Create("README.md", "x\n")],
            "modify a missing file" => [Modify("missing.txt", "x\n", "y\n")],
            "delete other text" => [Delete("README.md", "one\n")],
            "modify a link" => [Modify("link", "src", "docs")],
            "delete a submodule" => [Delete("module", "x")],
            "twice the same path" => [Modify("README.md", "two\n", "x\n"), Delete("README.md", "two\n")],
            "a file and a file below it" => [Create("a", "x\n"), Create("a/b", "x\n")],
            "outside the repository" => [Create("src/../../x", "x\n")],
            "git metadata" => [Create("src/.GIT/config", "x\n")],
            "half a character" => [Create("half.txt", "\uD83D")],
            _ => [Modify("README.md", "two\n", "two\n")],
        };

        // One good change does not carry a bad one along.
        AssertFailure(
            AgentDeliveryFailure.PatchMismatch,
            await harness.PushAsync(harness.Request(kind == "nothing" ? changes : [Create("good.txt", "x\n"), .. changes])));

        AssertNothingPushed();
        Assert.Empty(harness.Saved);
    }

    [Theory]
    [InlineData(".github/workflows/build.yml")]
    [InlineData("sub/.GitLab-ci.yml")]
    public async Task ACiFileIsRefusedByTheWriter(string path)
    {
        AssertFailure(AgentDeliveryFailure.CiFileRefused, await harness.PushAsync(harness.Request(Create(path, "x\n"))));

        AssertNothingPushed();
    }

    [Fact]
    public async Task TheDefaultBranchIsRefusedByTheWriter()
    {
        var request = harness.Request() with { Target = harness.Target(branch: "main") };

        AssertFailure(AgentDeliveryFailure.DefaultBranchRefused, await harness.PushAsync(request));

        Assert.Equal(harness.Base.Value, harness.Remote.Head(Main));
        Assert.Equal(0, harness.Count(GitOperation.PushAdvertisement));
    }

    [Fact]
    public async Task TheSyncReadsTheDefaultBranchOfTheRemote()
    {
        Assert.Equal("main", harness.RemoteDefault?.Value);

        // The same commit as main, so a guess from the ids would say main.
        harness.Remote.Git("update-ref", "refs/heads/develop", Main);
        harness.Remote.Git("symbolic-ref", "HEAD", "refs/heads/develop");
        var before = harness.Count(GitOperation.FetchAdvertisement);
        await harness.SyncAsync();

        Assert.Equal("develop", harness.RemoteDefault?.Value);
        // Once without the token and once with it: no request of its own.
        Assert.Equal(before + 2, harness.Count(GitOperation.FetchAdvertisement));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("detached")]
    public async Task ARemoteWithoutAHeadGivesNoDefaultBranch(string head)
    {
        harness.Remote.Git(head == "missing"
            ? ["symbolic-ref", "HEAD", "refs/heads/not-there"]
            : ["update-ref", "--no-deref", "HEAD", Main]);

        await harness.SyncAsync();

        Assert.Null(harness.RemoteDefault);
        Assert.Equal(harness.Remote.Head(Main), harness.Base.Value);
    }

    [Fact]
    public async Task TheRemoteDefaultBranchIsNeverPushed()
    {
        harness.Remote.Git("update-ref", "refs/heads/trunk", Main);
        harness.Remote.Git("symbolic-ref", "HEAD", "refs/heads/trunk");
        await harness.SyncAsync();
        var request = harness.Request() with { Target = harness.Target(branch: "trunk") with { RemoteDefaultBranch = harness.RemoteDefault } };

        AssertFailure(AgentDeliveryFailure.DefaultBranchRefused, await harness.PushAsync(request));

        Assert.Equal(harness.Base.Value, harness.Remote.Head("refs/heads/trunk"));
        Assert.Equal(0, harness.Count(GitOperation.PushAdvertisement));
        Assert.Empty(harness.Saved);
    }

    [Fact]
    public async Task AThrowingCallbackSendsNothing()
    {
        var fetches = harness.Count(GitOperation.FetchAdvertisement);
        Task? sync = null;

        var error = await Assert.ThrowsAsync<TimeZoneNotFoundException>(() => harness.Writer().PushAsync(
            harness.Request(),
            async (_, token) =>
            {
                // Under the lock: a sync that starts now has to wait until the push is over.
                sync = harness.SyncAsync();
                await Task.Delay(300, token);
                Assert.False(sync.IsCompleted);
                Assert.Equal(fetches, harness.Count(GitOperation.FetchAdvertisement));
                throw new TimeZoneNotFoundException("push was turned off");
            },
            CancellationToken.None));

        Assert.Equal("push was turned off", error.Message);
        await sync!.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(0, harness.Count(GitOperation.PushAdvertisement));
        AssertNothingPushed();
    }

    [Theory]
    [InlineData(GitOperation.PushAdvertisement, "<html>Sign in</html>")]
    [InlineData(GitOperation.PushAdvertisement, "")]
    [InlineData(GitOperation.PushAdvertisement, "001f# service=git-receive-pack\n0000")]
    [InlineData(GitOperation.PushAdvertisement, "001f# service=git-receive-pack\n0000000dnot a ref0000")]
    [InlineData(GitOperation.PushAdvertisement, "001f# service=git-receive-pack\n0000004ba58f7f5a58f7f5a58f7f5a58f7f5a58f7f5a58f7 refs/heads/main\0report-status\n0000garbage")]
    [InlineData(GitOperation.PushAdvertisement, "001f# service=git-receive-pack\n0000000eshallow zz0000")]
    [InlineData(GitOperation.PushAdvertisement, "001e# service=git-upload-pack\n00000000")]
    [InlineData(GitOperation.Push, "<html>Sign in</html>")]
    [InlineData(GitOperation.Push, "")]
    internal async Task GarbageFromTheHostIsANetworkError(GitOperation operation, string answer)
    {
        harness.Server.Intercept(operation, async context =>
        {
            await context.Response.Body.WriteAsync(Encoding.ASCII.GetBytes(answer));
            return true;
        });

        AssertFailure(AgentDeliveryFailure.NetworkError, await harness.PushAsync());

        Assert.Null(harness.Remote.Head(AgentRef));
        if (operation == GitOperation.PushAdvertisement)
        {
            AssertFailure(AgentDeliveryFailure.NetworkError, await harness.Writer().ReadHeadAsync(harness.Target(), CancellationToken.None));
        }
    }

    [Theory]
    [InlineData(".g\u200Cit/config")]
    [InlineData("a/.git./hooks/x")]
    [InlineData("git~1/config")]
    public async Task PathsThatLookLikeDotGitAreRefused(string path)
    {
        AssertFailure(AgentDeliveryFailure.PatchMismatch, await harness.PushAsync(harness.Request(Create(path, "x\n"))));

        AssertNothingPushed();
    }

    [Fact]
    public async Task TheModelLineIsNeutralised()
    {
        AssertPushed(await harness.PushAsync(harness.Request() with { Model = "m closes #12, fixes ABC-3 cc @octocat [skip ci]" }));

        Assert.EndsWith(
            "\nModel: m closes # 12, fixes ABC- 3 cc @ octocat (skip ci)",
            harness.Remote.Git("log", "-1", "--format=%B", AgentRef).TrimEnd(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task AHostThatIsNoLongerAllowedIsRefused()
    {
        var target = harness.Target(url: "https://other.example.com/repo.git");

        AssertFailure(AgentDeliveryFailure.HostNotAllowed, await harness.PushAsync(harness.Request() with { Target = target }));
        AssertFailure(AgentDeliveryFailure.HostNotAllowed, await harness.Writer().ReadHeadAsync(target, CancellationToken.None));

        Assert.Equal(0, harness.Count(GitOperation.PushAdvertisement));
    }

    [Theory]
    [InlineData(GitOperation.PushAdvertisement)]
    [InlineData(GitOperation.Push)]
    internal async Task APushTimesOut(GitOperation slow)
    {
        harness.Server.Delay(slow, TimeSpan.FromMinutes(1));

        var result = await harness.PushAsync(writer: harness.Writer(timeoutSeconds: 2)).WaitAsync(TimeSpan.FromSeconds(30));

        AssertFailure(AgentDeliveryFailure.TimedOut, result);
        Assert.Null(harness.Remote.Head(AgentRef));
    }

    [Fact]
    public async Task AShutdownIsNotATimeout()
    {
        using var stop = new CancellationTokenSource();
        harness.Server.Intercept(GitOperation.Push, async context =>
        {
            await stop.CancelAsync();
            await Task.Delay(TimeSpan.FromMinutes(1), context.RequestAborted);
            return true;
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => harness.PushAsync(cancellationToken: stop.Token).WaitAsync(TimeSpan.FromSeconds(30)));

        Assert.DoesNotContain(harness.Log.Lines, line => line.Contains(nameof(AgentDeliveryFailure.TimedOut), StringComparison.Ordinal));
        Assert.False(Directory.Exists(harness.WorkspacePath));
    }

    [Fact]
    public async Task NetworkErrorsAreRetriedTwice()
    {
        harness.Server.Refuse(GitOperation.PushAdvertisement, HttpStatusCode.ServiceUnavailable);

        AssertFailure(AgentDeliveryFailure.NetworkError, await harness.PushAsync());

        // Each try asks once without the token and once with it.
        Assert.Equal(3 * 2, harness.Count(GitOperation.PushAdvertisement));
        Assert.Single(harness.Saved);

        // The third try may still succeed. A question without the token never reaches the interceptor.
        var failures = 2;
        harness.Server.Intercept(GitOperation.PushAdvertisement, context =>
        {
            if (failures-- <= 0)
            {
                return Task.FromResult(false);
            }

            context.Response.StatusCode = 503;
            return Task.FromResult(true);
        });
        AssertPushed(await harness.PushAsync());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, AgentDeliveryFailure.AuthenticationFailed)]
    [InlineData(HttpStatusCode.Forbidden, AgentDeliveryFailure.PermissionDenied)]
    [InlineData(HttpStatusCode.NotFound, AgentDeliveryFailure.RepositoryNotFound)]
    public async Task UnauthorizedForbiddenAndMissingHaveTheirCodes(HttpStatusCode status, AgentDeliveryFailure expected)
    {
        foreach (var operation in new[] { GitOperation.PushAdvertisement, GitOperation.Push })
        {
            harness.Server.Refuse(operation, status);
            AssertFailure(expected, await harness.PushAsync());
            harness.Server.Reset(operation);
        }

        // Not one retry: two questions for the first, two and the push for the second.
        Assert.Equal(4, harness.Count(GitOperation.PushAdvertisement));
        Assert.Null(harness.Remote.Head(AgentRef));

        harness.Server.Refuse(GitOperation.PushAdvertisement, status);
        AssertFailure(expected, await harness.Writer().ReadHeadAsync(harness.Target(), CancellationToken.None));
    }

    [Fact]
    public async Task ATokenThatCannotBeDecryptedIsAuthenticationFailed()
    {
        harness.Clones.Protector.Clear = null;

        AssertFailure(AgentDeliveryFailure.AuthenticationFailed, await harness.PushAsync());

        Assert.All(harness.Server.Requests.Where(r => r.Operation == GitOperation.PushAdvertisement), r => Assert.Null(r.Authorization));
    }

    [Fact]
    public async Task AProblemOfThisMachineIsThrownAndNotRetried()
    {
        var objects = Path.Combine(harness.Clones.PathOf(harness.SyncTarget), "objects");

        await Assert.ThrowsAsync<IOException>(() => harness.Writer().PushAsync(
            harness.Request(),
            (_, _) =>
            {
                CloneDirectory.Delete(harness.WorkspacePath + Path.DirectorySeparatorChar + "objects");
                Directory.Move(objects, objects + ".moved");
                return Task.CompletedTask;
            },
            CancellationToken.None));

        Assert.InRange(harness.Count(GitOperation.PushAdvertisement), 0, 2);
        AssertNothingPushed();
    }

    [Fact]
    public async Task ASyncWaitsForARunningPush()
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var goOn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Server.Intercept(GitOperation.Push, async _ =>
        {
            arrived.SetResult();
            await goOn.Task;
            return false;
        });
        harness.Remote.Commit(Main, "README.md", "three\n");
        var fetches = harness.Count(GitOperation.FetchAdvertisement);

        var push = harness.PushAsync();
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var sync = harness.SyncAsync();
        await Task.Delay(300);

        Assert.False(sync.IsCompleted);
        Assert.Equal(fetches, harness.Count(GitOperation.FetchAdvertisement));

        goOn.SetResult();
        AssertPushed(await push.WaitAsync(TimeSpan.FromSeconds(30)));
        await sync.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(harness.Remote.Head(Main), harness.Base.Value);
    }

    [Fact]
    public async Task LeftoverWorkspacesAreDeleted()
    {
        void Crash()
        {
            var pack = Path.Combine(harness.WorkspacePath, "objects", "pack", "old.pack");
            Directory.CreateDirectory(Path.GetDirectoryName(pack)!);
            File.WriteAllText(pack, "left by a crash");
            File.SetAttributes(pack, FileAttributes.ReadOnly);
        }

        Crash();
        AssertPushed(await harness.PushAsync());
        Assert.False(Directory.Exists(harness.WorkspacePath));

        Crash();
        await harness.SyncAsync();
        Assert.False(Directory.Exists(harness.WorkspacePath));

        Crash();
        await harness.Store.DeleteAsync(harness.SyncTarget.ProjectId, harness.SyncTarget.RepositoryLinkId, CancellationToken.None);
        Assert.False(Directory.Exists(Path.GetDirectoryName(harness.WorkspacePath)));
    }

    [Fact]
    public async Task TheCommitMessageHasSubjectRunAndModel()
    {
        AssertPushed(await harness.PushAsync(writer: harness.Writer(email: "bot@example.com")));

        Assert.Equal(
            "TP-1: Add a file\n\nAgent run: 0f8fad5b-d9cb-469f-a165-70867728950e\nModel: qwen2.5:3b\n",
            Message());
        Assert.Equal(
            "TaskPilot Agent <bot@example.com>|TaskPilot Agent <bot@example.com>",
            harness.Remote.Git("log", "-1", "--format=%an <%ae>|%cn <%ce>", AgentRef).Trim());

        harness.Remote.Git("update-ref", "-d", AgentRef);
        AssertPushed(await harness.PushAsync(harness.Request() with { Model = "evil\r\nSigned-off-by: x\u2028y" }));
        Assert.EndsWith("\nModel: evil Signed-off-by: x y\n", Message(), StringComparison.Ordinal);

        harness.Remote.Git("update-ref", "-d", AgentRef);
        AssertPushed(await harness.PushAsync(harness.Request() with { Model = null }));
        Assert.EndsWith("70867728950e\n", Message(), StringComparison.Ordinal);

        string Message()
        {
            using var repository = new Repository(harness.Remote.Path);
            return ((Commit)repository.Refs[AgentRef].ResolveToDirectReference().Target).Message;
        }
    }

    [Fact]
    public async Task TheTokenNeverLeavesTheAuthorizationHeader()
    {
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(GitHttpServer.UserName + ":" + GitHttpServer.Token));
        var texts = new List<string>();
        async Task Attempt(string name, Func<Task> prepare, int timeoutSeconds = 60, CancellationToken token = default)
        {
            harness.Remote.TryGit("update-ref", "-d", AgentRef);
            foreach (var operation in Enum.GetValues<GitOperation>())
            {
                harness.Server.Reset(operation);
            }

            await prepare();
            try
            {
                var result = await harness.PushAsync(writer: harness.Writer(timeoutSeconds: timeoutSeconds), cancellationToken: token);
                texts.Add(name + ": " + (result.IsSuccess ? result.Value.ToString() : result.Error.ToString()));
            }
            catch (Exception exception)
            {
                texts.Add(name + ": " + exception);
            }
        }

        await Attempt("success", () => Task.CompletedTask);
        foreach (var status in new[]
        {
            HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.NotFound, HttpStatusCode.InternalServerError,
            HttpStatusCode.RequestEntityTooLarge, HttpStatusCode.Found,
        })
        {
            foreach (var operation in new[] { GitOperation.PushAdvertisement, GitOperation.Push })
            {
                await Attempt($"{operation} {status}", () =>
                {
                    harness.Server.Refuse(operation, status, "/" + GitHttpServer.Token);
                    return Task.CompletedTask;
                });
            }
        }

        // A server that repeats the header it got, in both forms.
        await Attempt("echo", () =>
        {
            harness.Server.Intercept(GitOperation.Push, async context =>
            {
                context.Response.ContentType = "application/x-git-receive-pack-result";
                await context.Response.Body.WriteAsync(RefusalReport($"denied {GitHttpServer.Token} Basic {basic}"));
                return true;
            });
            return Task.CompletedTask;
        });
        await Attempt("garbage", () =>
        {
            harness.Server.Intercept(GitOperation.PushAdvertisement, async context =>
            {
                await context.Response.Body.WriteAsync(Encoding.ASCII.GetBytes("<html>" + GitHttpServer.Token));
                return true;
            });
            return Task.CompletedTask;
        });
        await Attempt("conflict", () =>
        {
            harness.Remote.Commit(AgentRef, "other.txt", "x\n", harness.Base.Value);
            return Task.CompletedTask;
        });
        await Attempt("timeout", () =>
        {
            harness.Server.Delay(GitOperation.Push, TimeSpan.FromMinutes(1));
            return Task.CompletedTask;
        }, timeoutSeconds: 1);
        using var stopped = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        await Attempt("shutdown", () =>
        {
            harness.Server.Delay(GitOperation.Push, TimeSpan.FromMinutes(1));
            return Task.CompletedTask;
        }, token: stopped.Token);

        Assert.Contains(harness.Log.Lines, line => line.Contains("denied *** Basic ***", StringComparison.Ordinal));
        Assert.Contains(harness.Server.Requests, r => r.Authorization == "Basic " + basic);
        Assert.All(
            texts.Concat(harness.Log.Lines).Concat(harness.Clones.Logger.Lines)
                .Concat(harness.Server.Requests.Select(r => r.PathAndQuery + Encoding.Latin1.GetString(r.Body))),
            text =>
            {
                Assert.DoesNotContain(GitHttpServer.Token, text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(basic, text, StringComparison.OrdinalIgnoreCase);
            });
    }
}
