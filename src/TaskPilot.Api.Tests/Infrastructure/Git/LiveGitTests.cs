using LibGit2Sharp;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Git;
using Xunit.Abstractions;

namespace TaskPilot.Api.Tests.Infrastructure.Git;

/// <summary>Skipped unless <c>TASKPILOT_LIVE_GIT=1</c> (opt-in live tests, trait <c>LiveGit</c>; outbound https needed).</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LiveGitFactAttribute : FactAttribute
{
    public const string Variable = "TASKPILOT_LIVE_GIT";

    public LiveGitFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(Variable) != "1")
        {
            Skip = $"Set {Variable}=1 to run the live Git tests.";
        }
    }
}

[Trait("Category", "LiveGit")]
public class LiveGitTests(ITestOutputHelper output)
{
    private const string HelloWorld = "https://github.com/octocat/Hello-World";

    [LiveGitFact]
    public async Task ClonesAPublicRepositoryShallowThroughThePinnedTransport()
    {
        using var harness = new CloneStoreHarness();
        // The real resolver, so the address filter and the pinned connection are in the path.
        var store = new RepositoryCloneStore(
            Microsoft.Extensions.Options.Options.Create(new GitOptions { ClonesRoot = harness.ClonesRoot }),
            harness.Protector,
            new GitHostConnections(new DnsHostAddressResolver(), GitTestHosts.None),
            harness.Logger);
        var target = harness.Target(url: HelloWorld, branch: "master");

        // Twice: the second sync replaces the clone of the first.
        for (var sync = 1; sync <= 2; sync++)
        {
            var result = await store.SyncAsync(target, CancellationToken.None);

            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
            var outcome = result.Value;
            output.WriteLine(
                $"sync {sync}: head={outcome.HeadCommit} size={outcome.SizeBytes} branches="
                + string.Join(',', outcome.Branches.Select(b => b.Name.Value)));
            Assert.Contains(outcome.Branches, b => b.Name.Value == "master" && b.HeadCommit == outcome.HeadCommit);
            Assert.Contains(outcome.Branches, b => b.Name.Value == "test");
        }

        Assert.True(store.TryGetClonePath(target.ProjectId, target.RepositoryLinkId, out var path));
        using var clone = new Repository(path);
        Assert.True(clone.Info.IsShallow);
        var head = (Commit)clone.Refs["refs/remotes/origin/master"].ResolveToDirectReference().Target;
        Assert.Single(clone.Commits.QueryBy(new CommitFilter { IncludeReachableFrom = head }));
        Assert.NotNull(head["README"]);
        Assert.Equal(HelloWorld, clone.Network.Remotes["origin"].Url);
        // A public repository never asks for a credential.
        Assert.Equal(0, harness.Protector.Unprotected);
    }

    [LiveGitFact]
    public async Task ARepositoryThatDoesNotExistFailsWithAFixedReason()
    {
        using var harness = new CloneStoreHarness();
        var store = new RepositoryCloneStore(
            Microsoft.Extensions.Options.Options.Create(new GitOptions { ClonesRoot = harness.ClonesRoot }),
            harness.Protector,
            new GitHostConnections(new DnsHostAddressResolver(), GitTestHosts.None),
            harness.Logger);

        var result = await store.SyncAsync(
            harness.Target(url: "https://github.com/octocat/this-repository-does-not-exist-taskpilot"), CancellationToken.None);

        // GitHub challenges instead of answering 404, so that private repositories cannot be discovered.
        var failure = CloneStoreHarness.FailureOf(result);
        output.WriteLine($"failure={failure}");
        Assert.Contains(failure, new[] { RepositorySyncFailure.AuthenticationFailed, RepositorySyncFailure.RepositoryNotFound });
    }
}
