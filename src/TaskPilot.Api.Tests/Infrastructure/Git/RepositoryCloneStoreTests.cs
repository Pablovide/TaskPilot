using System.Security.Cryptography;
using System.Text;
using LibGit2Sharp;
using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Api.Tests.Infrastructure.Git;

public sealed class RepositoryCloneStoreTests : IDisposable
{
    private readonly CloneStoreHarness harness = new();
    private readonly SourceRepository source = SourceRepository.WithBranches();

    public void Dispose()
    {
        source.Dispose();
        harness.Dispose();
    }

    private string Tip(string branch)
    {
        using var repository = source.Open();
        return repository.Branches[branch].Tip.Sha;
    }

    [Fact]
    public async Task ASyncMakesABareCloneOfTheRemoteBranchesAndReportsThem()
    {
        var store = harness.Store();
        var target = harness.Target();

        var result = await store.SyncFromAsync(target, source.Path, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(Tip("main"), result.Value.HeadCommit.Value);
        Assert.True(result.Value.SizeBytes > 0);
        // Newest commit first.
        Assert.Equal(["feature/search", "develop", "main"], result.Value.Branches.Select(b => b.Name.Value));
        Assert.Equal(Tip("develop"), result.Value.Branches[1].HeadCommit.Value);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 12, 1, 0, TimeSpan.Zero), result.Value.Branches[2].LastCommitAt);

        Assert.True(store.TryGetClonePath(target.ProjectId, target.RepositoryLinkId, out var path));
        Assert.Equal(harness.PathOf(target), path);
        using var clone = new Repository(path);
        Assert.True(clone.Info.IsBare);
        Assert.Equal(Tip("main"), ((Commit)clone.Refs["refs/remotes/origin/main"].ResolveToDirectReference().Target).Sha);
        var remote = clone.Network.Remotes["origin"];
        Assert.Equal(source.Path, remote.Url);
        Assert.Equal("+refs/heads/*:refs/remotes/origin/*", Assert.Single(remote.FetchRefSpecs).Specification);
    }

    [Fact]
    public async Task TheCloneHasNoWorkingTreeHooksOrTags()
    {
        using (var repository = source.Open())
        {
            repository.ApplyTag("v1");
        }

        var target = harness.Target();

        await harness.Store().SyncFromAsync(target, source.Path, CancellationToken.None);

        var path = harness.PathOf(target);
        Assert.False(Directory.Exists(Path.Combine(path, "hooks")));
        Assert.False(File.Exists(Path.Combine(path, "README.md")));
        Assert.False(Directory.Exists(Path.Combine(path, "src")));
        Assert.DoesNotContain("hookspath", File.ReadAllText(Path.Combine(path, "config")), StringComparison.OrdinalIgnoreCase);
        using var clone = new Repository(path);
        Assert.Empty(clone.Tags);
        Assert.Equal(
            [Path.GetFileName(path)],
            Directory.GetDirectories(Path.GetDirectoryName(path)!).Select(Path.GetFileName));
    }

    [Fact]
    public async Task TheTokenIsNeverWrittenAndIsOnlyDecryptedWhenTheRemoteAsks()
    {
        const string token = "fake-token-0123456789";
        harness.Protector.Clear = token;
        var target = harness.Target(ciphertext: "cipher-of-the-fake-token");

        var result = await harness.Store().SyncFromAsync(target, source.Path, CancellationToken.None);

        Assert.True(result.IsSuccess);
        // A file path never asks for credentials, so nothing was decrypted.
        Assert.Equal(0, harness.Protector.Unprotected);
        var config = File.ReadAllText(Path.Combine(harness.PathOf(target), "config"));
        Assert.DoesNotContain(token, config);
        Assert.DoesNotContain("cipher-of-the-fake-token", config);
        foreach (var file in Directory.EnumerateFiles(harness.ClonesRoot, "*", SearchOption.AllDirectories))
        {
            Assert.DoesNotContain(token, Encoding.UTF8.GetString(File.ReadAllBytes(file)));
        }

        Assert.DoesNotContain(harness.Logger.Lines, line => line.Contains(token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASecondSyncPicksUpNewCommitsAndForgetsDeletedBranches()
    {
        var store = harness.Store();
        var target = harness.Target();
        var first = await store.SyncFromAsync(target, source.Path, CancellationToken.None);

        source.Write("new.txt", "new\n");
        var head = source.Commit("new work");
        using (var repository = source.Open())
        {
            repository.Branches.Remove("develop");
        }

        var second = await store.SyncFromAsync(target, source.Path, CancellationToken.None);

        Assert.NotEqual(first.Value.HeadCommit, second.Value.HeadCommit);
        Assert.Equal(head, second.Value.HeadCommit.Value);
        Assert.Equal(["main", "feature/search"], second.Value.Branches.Select(b => b.Name.Value));
        using var clone = new Repository(harness.PathOf(target));
        Assert.Null(clone.Refs["refs/remotes/origin/develop"]);
        Assert.NotNull(clone.Lookup<Commit>(head));
    }

    [Fact]
    public async Task TheSnapshotKeepsAtMostFiveHundredBranchesAndAlwaysTheDefaultOne()
    {
        source.Write("newer.txt", "newer\n");
        source.Checkout("develop");
        var newest = source.Commit("newest");
        source.Checkout("main");
        using (var repository = source.Open())
        {
            for (var i = 0; i < RepositoryLink.MaxBranches; i++)
            {
                repository.Refs.Add($"refs/heads/bulk/{i:D4}", newest);
            }
        }

        var result = await harness.Store().SyncFromAsync(harness.Target(), source.Path, CancellationToken.None);

        Assert.Equal(RepositoryLink.MaxBranches, result.Value.Branches.Count);
        // main is the oldest of all and stays.
        Assert.Equal("main", result.Value.Branches[^1].Name.Value);
    }

    [Fact]
    public async Task AMissingDefaultBranchFailsAndLeavesNoCloneOnTheFirstSync()
    {
        var store = harness.Store();
        var target = harness.Target(branch: "release");

        var result = await store.SyncFromAsync(target, source.Path, CancellationToken.None);

        Assert.Equal(RepositorySyncFailure.DefaultBranchNotFound, CloneStoreHarness.FailureOf(result));
        Assert.Equal(RepositorySyncFailures.DefaultBranchNotFound, result.Error.Description);
        Assert.False(store.TryGetClonePath(target.ProjectId, target.RepositoryLinkId, out _));
        Assert.Empty(Directory.GetDirectories(Path.GetDirectoryName(harness.PathOf(target))!));
    }

    [Fact]
    public async Task AFailedSyncKeepsTheCloneOfTheLastSuccess()
    {
        var store = harness.Store();
        var linkId = RepositoryLinkId.New();
        await store.SyncFromAsync(harness.Target(linkId), source.Path, CancellationToken.None);
        var head = Tip("main");

        var result = await store.SyncFromAsync(harness.Target(linkId, branch: "release"), source.Path, CancellationToken.None);

        Assert.Equal(RepositorySyncFailure.DefaultBranchNotFound, CloneStoreHarness.FailureOf(result));
        Assert.True(store.TryGetClonePath(harness.ProjectId, linkId, out var path));
        using var clone = new Repository(path);
        Assert.NotNull(clone.Lookup<Commit>(head));
    }

    [Fact]
    public async Task AMissingRepositoryIsABusinessFailureWithoutTheAddressInTheMessageOrTheLog()
    {
        using var nowhere = new TempFolder();
        var missing = Path.Combine(nowhere.Path, "no-such-repository");

        var result = await harness.Store().SyncFromAsync(harness.Target(), missing, CancellationToken.None);

        var failure = CloneStoreHarness.FailureOf(result);
        Assert.Contains(failure, new[] { RepositorySyncFailure.RepositoryNotFound, RepositorySyncFailure.NetworkError });
        Assert.Equal(RepositorySyncFailures.MessageFor(failure), result.Error.Description);
        Assert.DoesNotContain(harness.Logger.Lines, line => line.Contains("no-such-repository", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARepositoryOverTheSizeLimitIsDeleted()
    {
        // Random bytes do not compress.
        source.Write("big.bin", RandomNumberGenerator.GetBytes(3 * 1024 * 1024));
        source.Commit("big file");
        var store = harness.Store(maxSizeMB: 1);
        var target = harness.Target();

        var result = await store.SyncFromAsync(target, source.Path, CancellationToken.None);

        Assert.Equal(RepositorySyncFailure.RepositoryTooLarge, CloneStoreHarness.FailureOf(result));
        Assert.False(store.TryGetClonePath(target.ProjectId, target.RepositoryLinkId, out _));
        Assert.Empty(Directory.GetDirectories(Path.GetDirectoryName(harness.PathOf(target))!));
    }

    [Fact]
    public async Task ARepositoryThatGrowsOverTheLimitLosesItsCloneToo()
    {
        var store = harness.Store(maxSizeMB: 1);
        var target = harness.Target();
        Assert.True((await store.SyncFromAsync(target, source.Path, CancellationToken.None)).IsSuccess);

        source.Write("big.bin", RandomNumberGenerator.GetBytes(3 * 1024 * 1024));
        source.Commit("big file");
        var result = await store.SyncFromAsync(target, source.Path, CancellationToken.None);

        Assert.Equal(RepositorySyncFailure.RepositoryTooLarge, CloneStoreHarness.FailureOf(result));
        Assert.False(Directory.Exists(harness.PathOf(target)));
    }

    [Fact]
    public async Task ANewAddressRecreatesTheClone()
    {
        using var other = new SourceRepository();
        other.Write("other.txt", "other\n");
        var otherHead = other.Commit("other repository");
        var store = harness.Store();
        var target = harness.Target();
        await store.SyncFromAsync(target, source.Path, CancellationToken.None);
        var oldHead = Tip("main");

        var result = await store.SyncFromAsync(target, other.Path, CancellationToken.None);

        Assert.Equal(otherHead, result.Value.HeadCommit.Value);
        Assert.Equal("main", Assert.Single(result.Value.Branches).Name.Value);
        using var clone = new Repository(harness.PathOf(target));
        Assert.Equal(other.Path, clone.Network.Remotes["origin"].Url);
        Assert.Null(clone.Lookup<Commit>(oldHead));
    }

    [Fact]
    public async Task ANewAddressThatFailsDoesNotKeepTheCloneOfTheOldOne()
    {
        using var empty = new SourceRepository();
        var store = harness.Store();
        var target = harness.Target();
        await store.SyncFromAsync(target, source.Path, CancellationToken.None);

        var result = await store.SyncFromAsync(target, empty.Path, CancellationToken.None);

        Assert.Equal(RepositorySyncFailure.DefaultBranchNotFound, CloneStoreHarness.FailureOf(result));
        Assert.False(Directory.Exists(harness.PathOf(target)));
    }

    [Fact]
    public async Task ASuccessRemovesTheOtherLinkFoldersOfTheProjectAndNothingElse()
    {
        var store = harness.Store();
        var old = harness.Target();
        await store.SyncFromAsync(old, source.Path, CancellationToken.None);
        var projectFolder = Path.GetDirectoryName(harness.PathOf(old))!;
        var leftover = Path.Combine(projectFolder, Guid.NewGuid().ToString("D") + ".new");
        var unrelated = Path.Combine(projectFolder, "keep-me");
        var otherProject = Path.Combine(harness.ClonesRoot, Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"));
        foreach (var folder in new[] { leftover, unrelated, otherProject })
        {
            Directory.CreateDirectory(folder);
        }

        var current = harness.Target();
        await store.SyncFromAsync(current, source.Path, CancellationToken.None);

        Assert.False(Directory.Exists(harness.PathOf(old)));
        Assert.False(Directory.Exists(leftover));
        Assert.True(Directory.Exists(harness.PathOf(current)));
        Assert.True(Directory.Exists(unrelated));
        Assert.True(Directory.Exists(otherProject));
    }

    [Fact]
    public async Task DeleteRemovesTheCloneWithItsReadOnlyFilesAndTheEmptyProjectFolder()
    {
        var store = harness.Store();
        var target = harness.Target();
        await store.SyncFromAsync(target, source.Path, CancellationToken.None);
        var path = harness.PathOf(target);
        var readOnly = Path.Combine(path, "read-only.pack");
        File.WriteAllText(readOnly, "x");
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);

        await store.DeleteAsync(target.ProjectId, target.RepositoryLinkId, CancellationToken.None);

        Assert.False(Directory.Exists(path));
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
        Assert.False(store.TryGetClonePath(target.ProjectId, target.RepositoryLinkId, out _));
        // Deleting what is not there succeeds.
        await store.DeleteAsync(target.ProjectId, target.RepositoryLinkId, CancellationToken.None);
    }

    [Fact]
    public async Task ACallerThatCancelsGetsACancellationAndNoRecordedFailure()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => harness.Store().SyncFromAsync(harness.Target(), source.Path, cancelled.Token));
    }

    [Fact]
    public async Task AClonesRootThatCannotBeUsedIsAnInfrastructureException()
    {
        // A file where the project folder must go.
        Directory.CreateDirectory(harness.ClonesRoot);
        File.WriteAllText(Path.Combine(harness.ClonesRoot, harness.ProjectId.Value.ToString("D")), "in the way");

        await Assert.ThrowsAsync<IOException>(
            () => harness.Store().SyncFromAsync(harness.Target(), source.Path, CancellationToken.None));
    }

    [Fact]
    public void TheStoreAndTheLocatorAreOneInstance()
    {
        var services = new ServiceCollection().AddRepositoryCloneStore();
        services.AddSingleton<TaskPilot.Domain.Agents.Llm.ISecretProtector>(harness.Protector);
        services.AddLogging();
        using var provider = services.BuildServiceProvider();

        Assert.Same(
            provider.GetRequiredService<IRepositoryCloneStore>(),
            (object)provider.GetRequiredService<IRepositoryCloneLocator>());
    }

    [Fact]
    public void TheSelfCheckLogsTheLibraryVersionOnce()
    {
        var logger = new RecordingLogger<GitSelfCheck>();
        var check = new GitSelfCheck(logger);

        check.Run();
        check.Run();

        Assert.Contains("LibGit2Sharp", Assert.Single(logger.Lines));
    }
}
