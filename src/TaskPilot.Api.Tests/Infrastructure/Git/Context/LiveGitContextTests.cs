using LibGit2Sharp;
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

    [LiveGitContextFact]
    public void AContextIsBuiltFromAPublicRepository()
    {
        using var clone = new BareRepositoryFixture();
        using (var repository = new Repository(clone.Path))
        {
            // A remote of the temp repository only; nothing is ever pushed.
            repository.Network.Remotes.Add("origin", Url);
            Commands.Fetch(repository, "origin", ["+refs/heads/*:refs/remotes/origin/*"], new FetchOptions(), logMessage: null);
        }

        var result = Success(new TaskPilot.Infrastructure.Git.Context.RepositoryContextBuilder(
                new TaskPilot.Domain.Agents.Llm.CharacterTokenEstimator())
            .Build(clone.Path, Source("master"), Request("hello world readme", 2000), CancellationToken.None));

        output.WriteLine(result.Context);
        Assert.Equal(40, result.Commit.Length);
        Assert.Contains(result.Files, file => file.Path == "README");
        Assert.InRange(result.TokensUsed, 1, 2000);
    }
}
