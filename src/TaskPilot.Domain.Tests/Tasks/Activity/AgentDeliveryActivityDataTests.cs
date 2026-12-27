using System.Reflection;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tests.Common.Conventions;

namespace TaskPilot.Domain.Tests.Tasks.Activity;

/// <summary>
/// The <c>data</c> of the two delivery entries (G7). The builder is internal and its handlers arrive with git delivery WS3, so it is
/// called by reflection until then.
/// </summary>
public sealed class AgentDeliveryActivityDataTests
{
    private static readonly AgentRunId Run = AgentRunId.From(new Guid("0e1f2a3b-4c5d-4e6f-8a7b-9c0d1e2f3a4b"));

    private static readonly BranchName Branch = BranchName.Create("feature/x").Value;

    private static readonly CommitSha Commit = CommitSha.Create("7fd1a60b01f91b314f59955a4e4d4e80d8edf11d").Value;

    [Fact]
    public void DeliveredNamesTheBranchTheShortCommitAndThePullRequest()
    {
        Assert.Equal(
            """{"v":1,"runId":"0e1f2a3b-4c5d-4e6f-8a7b-9c0d1e2f3a4b","branch":"feature/x","commit":"7fd1a60","pullRequestNumber":12,"pullRequestUrl":"https://github.com/org/repo/pull/12"}""",
            Build("Delivered", Run, Branch, Commit, 12, new Uri("https://github.com/org/repo/pull/12")));
        Assert.Equal(
            """{"v":1,"runId":"0e1f2a3b-4c5d-4e6f-8a7b-9c0d1e2f3a4b","branch":"feature/x","commit":"7fd1a60"}""",
            Build("Delivered", Run, Branch, Commit, null, null));
    }

    [Fact]
    public void DeliveryFailedNamesTheStatusAndTheCode() => Assert.Equal(
        """{"v":1,"runId":"0e1f2a3b-4c5d-4e6f-8a7b-9c0d1e2f3a4b","status":"Pushed","failureCode":"RateLimited"}""",
        Build("DeliveryFailed", Run, AgentDeliveryStatus.Pushed, AgentDeliveryFailure.RateLimited));

    private static string Build(string method, params object?[] arguments) => (string)DomainAssembly.ImplAssembly
        .GetType("TaskPilot.Domain.Tasks.Activity.AgentRunActivityData", throwOnError: true)!
        .GetMethod(method, BindingFlags.Public | BindingFlags.Static)!
        .Invoke(null, arguments)!;
}
