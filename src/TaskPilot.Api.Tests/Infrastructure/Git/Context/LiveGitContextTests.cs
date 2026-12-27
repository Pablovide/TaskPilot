using TaskPilot.Infrastructure.Git;
using Xunit.Abstractions;
using static TaskPilot.Api.Tests.Infrastructure.Git.Context.ContextTestSupport;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Context;

/// <summary>Skipped unless <c>TASKPILOT_LIVE_GIT=1</c> (opt-in, needs outbound HTTPS; 3.5b G12, trait <c>LiveGit</c>).</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LiveGitContextFactAttribute : FactAttribute
{
    public LiveGitContextFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("TASKPILOT_LIVE_GIT") != "1")
        {
            Skip = "Set TASKPILOT_LIVE_GIT=1 to run the live Git tests.";
        }
    }
}

[Trait("Category", "LiveGit")]
public sealed class LiveGitContextTests(ITestOutputHelper output)
{
    // A tiny public repository, fetched anonymously into the bare layout of the clone store. Its default branch is "master".
    private const string Url = "https://github.com/octocat/Hello-World";

    // DECISION (lead, phase 7): the clone comes from the real clone store (pinned transport, address filter), as in production. A
    // direct LibGit2Sharp fetch fails with "No fetch session" once the store has registered its https subtransport in the same
    // process (fail closed: no unpinned fetch), which made this test fail whenever it ran after LiveGitTests.
    [LiveGitContextFact]
    public async Task AContextIsBuiltFromAPublicRepository()
    {
        using var harness = new CloneStoreHarness();
        var store = new RepositoryCloneStore(
            Microsoft.Extensions.Options.Options.Create(new GitOptions { ClonesRoot = harness.ClonesRoot }),
            harness.Protector,
            new GitHostConnections(new DnsHostAddressResolver(), GitTestHosts.None),
            harness.Logger);
        var target = harness.Target(url: Url, branch: "master");
        var synced = await store.SyncAsync(target, CancellationToken.None);
        Assert.True(synced.IsSuccess, synced.IsFailure ? synced.Error.Description : null);
        Assert.True(store.TryGetClonePath(target.ProjectId, target.RepositoryLinkId, out var clonePath));

        var result = Success(new TaskPilot.Infrastructure.Git.Context.RepositoryContextBuilder(
                new TaskPilot.Domain.Agents.Llm.CharacterTokenEstimator())
            .Build(clonePath, Source("master"), Request("hello world readme", 2000), CancellationToken.None));

        output.WriteLine(result.Context);
        Assert.Equal(40, result.Commit.Length);
        Assert.Contains(result.Files, file => file.Path == "README");
        Assert.InRange(result.TokensUsed, 1, 2000);
    }
}
