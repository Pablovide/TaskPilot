using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Git;
using TaskPilot.Infrastructure.Git.Push;
using TaskPilot.Infrastructure.PullRequests;
using Xunit.Abstractions;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Push;

/// <summary>
/// Skipped unless both <c>TASKPILOT_GIT_LIVE_REPO</c> and <c>TASKPILOT_GIT_LIVE_TOKEN</c> are set (trait <c>LiveGitDelivery</c>).
/// It writes to a real repository, so it is never part of a normal run or of CI.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LiveGitDeliveryFactAttribute : FactAttribute
{
    public const string RepositoryVariable = "TASKPILOT_GIT_LIVE_REPO";
    public const string TokenVariable = "TASKPILOT_GIT_LIVE_TOKEN";

    /// <summary>Optional: the branch the pull request goes to, <c>main</c> when unset.</summary>
    public const string BranchVariable = "TASKPILOT_GIT_LIVE_DEFAULT_BRANCH";

    public LiveGitDeliveryFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RepositoryVariable))
            || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TokenVariable)))
        {
            Skip = $"Set {RepositoryVariable} and {TokenVariable} to push a new branch and open a pull request on a real repository.";
        }
    }
}

[Trait("Category", "LiveGitDelivery")]
public class LiveGitDeliveryTests(ITestOutputHelper output)
{
    [LiveGitDeliveryFact]
    public async Task PushesANewBranchAndOpensOnePullRequest()
    {
        var url = Environment.GetEnvironmentVariable(LiveGitDeliveryFactAttribute.RepositoryVariable)!;
        var token = Environment.GetEnvironmentVariable(LiveGitDeliveryFactAttribute.TokenVariable)!;
        var defaultBranch = Environment.GetEnvironmentVariable(LiveGitDeliveryFactAttribute.BranchVariable) is { Length: > 0 } named ? named : "main";

        using var clones = new CloneStoreHarness();
        clones.Protector.Clear = token;
        var options = Options.Create(new GitOptions { ClonesRoot = clones.ClonesRoot });
        // The product's own resolver, address filter and allow-list: only the three known hosts pass.
        var connections = new GitHostConnections(new DnsHostAddressResolver(), GitTestHosts.None);
        var policy = new RepositoryUrlPolicy(options);
        var store = new RepositoryCloneStore(options, clones.Protector, connections, clones.Logger);
        var log = new RecordingLogger<RepositoryWriter>();
        var writer = new RepositoryWriter(store, connections, policy, clones.Protector, options, log);
        var pullRequests = new PullRequestClient(clones.Protector, connections, null, NullLogger<PullRequestClient>.Instance);

        var link = clones.Target(url: url, branch: defaultBranch, ciphertext: "live");
        Assert.True(pullRequests.Supports(link.Url), "Use a repository on github.com, gitlab.com or bitbucket.org.");
        var synced = await store.SyncAsync(link, CancellationToken.None);
        Assert.True(synced.IsSuccess, synced.IsFailure ? synced.Error.Code : null);

        var run = AgentRunId.New();
        var name = $"taskpilot-live/{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}";
        var target = new RepositoryPushTarget(
            link.ProjectId, link.RepositoryLinkId, link.Url, link.DefaultBranch, link.Credential!, BranchName.Create(name).Value);
        var before = await writer.ReadHeadAsync(target, CancellationToken.None);
        Assert.True(before.IsSuccess, before.IsFailure ? before.Error.Code : null);
        Assert.False(before.Value.Exists, "The branch of this run must be new.");

        var subject = CommitSubject.Create("LIVE-1", "Check the TaskPilot delivery").Value;
        output.WriteLine($"branch: {name}");
        var pushed = await writer.PushAsync(
            new RepositoryPushRequest(
                target,
                synced.Value.HeadCommit,
                [new DeliveryChange($"{name}.md", EditKind.Create, null, "Written by the opt-in live test of TaskPilot. Do not merge.\n")],
                subject,
                run,
                "live-test",
                DateTimeOffset.UtcNow),
            (_, _) => Task.CompletedTask,
            CancellationToken.None);
        Assert.True(pushed.IsSuccess, pushed.IsFailure ? pushed.Error.Code : null);
        output.WriteLine($"commit: {pushed.Value.Value}");

        var request = new PullRequestRequest(
            link.Url,
            link.Credential!,
            target.Branch,
            target.DefaultBranch,
            subject,
            link.ProjectId,
            TaskItemId.New(),
            "LIVE-1",
            run,
            "Opened by the opt-in live test of TaskPilot. Close it without merging and delete the branch.",
            string.Empty,
            "Nothing was executed.",
            "live-test",
            TokenUsage.Create(0, 0).Value,
            null);
        var opened = await pullRequests.EnsureAsync(request, CancellationToken.None);
        Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Code : null);
        output.WriteLine($"pull request: {opened.Value.Url}");

        // The second call finds the first one through the real list request of the host.
        var again = await pullRequests.EnsureAsync(request, CancellationToken.None);
        Assert.True(again.IsSuccess, again.IsFailure ? again.Error.Code : null);
        Assert.Equal(opened.Value, again.Value);

        // The commit is on its own branch and on no other one.
        var after = await store.SyncAsync(link, CancellationToken.None);
        Assert.True(after.IsSuccess, after.IsFailure ? after.Error.Code : null);
        var holding = after.Value.Branches.Where(branch => branch.HeadCommit == pushed.Value).Select(branch => branch.Name.Value);
        Assert.Equal([name], holding);
        Assert.DoesNotContain(log.Lines.Concat(clones.Logger.Lines), line => line.Contains(token, StringComparison.Ordinal));
    }
}
