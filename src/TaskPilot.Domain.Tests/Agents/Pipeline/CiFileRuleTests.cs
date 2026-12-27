using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Pipeline.Edits;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

/// <summary>G6: with agent push on, the implementer cannot edit the files that configure the repository's CI.</summary>
public sealed class CiFileRuleTests
{
    private const string Workflow = ".github/workflows/build.yml";
    private const string Rule = "CI files cannot be edited";

    [Theory]
    [InlineData(Workflow)]
    [InlineData("sub/.GitHub/dependabot.yml")]
    [InlineData(".gitlab/ci/build.yml")]
    [InlineData("deep/er/.GitLab-CI.yml")]
    [InlineData("bitbucket-pipelines.yml")]
    [InlineData(".circleci/config.yml")]
    [InlineData("Jenkinsfile")]
    public void CiFilesAreRefusedOnlyWithAgentPush(string path)
    {
        foreach (var (edit, file) in new[]
        {
            (EditSetTests.Create(path, "x\n"), EditSetTests.Missing(path)),
            (EditSetTests.Modify(path, "a", "b"), EditSetTests.Present(path, "a\n")),
            (EditSetTests.Delete(path), EditSetTests.Present(path, "a\n")),
        })
        {
            Assert.True(EditSet.Apply([edit], [file], 1000).IsValid);

            var refused = EditSet.Apply([edit], [file], 1000, willBePushed: true);
            Assert.False(refused.IsValid);
            Assert.StartsWith($"Edit #1 ({path}): {Rule}", refused.Summary, StringComparison.Ordinal);
        }

        Assert.True(EditSet.Apply(
            [EditSetTests.Create("docs/github.md", "x\n")], [EditSetTests.Missing("docs/github.md")], 1000, willBePushed: true).IsValid);
    }

    /// <summary>The edits (in both orders) that turn a file into a folder or a folder into a file.</summary>
    public static TheoryData<string, string> FileAndFolder => new()
    {
        { "util", "util/index.txt" }, // the file is deleted, the folder is new
        { "util", "util/deep/er/index.txt" },
        { "dir/a.txt", "dir" }, // the only file of the folder is deleted, the file is new
    };

    [Theory]
    [MemberData(nameof(FileAndFolder))]
    public void AFileThatBecomesAFolderIsRefusedBeforeAPush(string deleted, string created)
    {
        var (delete, create) = (EditSetTests.Delete(deleted), EditSetTests.Create(created, "x\n"));
        RepositoryFileState[] files = [EditSetTests.Present(deleted, "a\n"), EditSetTests.Missing(created)];

        foreach (var (edits, last) in new[] { (new[] { delete, create }, created), ([create, delete], deleted) })
        {
            var refused = EditSet.Apply(edits, files, 1000, willBePushed: true);

            Assert.False(refused.IsValid);
            Assert.StartsWith($"Edit #2 ({last}): ", refused.Summary, StringComparison.Ordinal);
            Assert.Contains("is a file and also the folder of", refused.Summary, StringComparison.Ordinal);
        }

        // A name that only starts the same is no folder, and an edit that is taken back does not count.
        Assert.True(EditSet.Apply(
            [EditSetTests.Delete("util"), EditSetTests.Create("util.txt", "x\n")],
            [EditSetTests.Present("util", "a\n"), EditSetTests.Missing("util.txt")], 1000, willBePushed: true).IsValid);
        Assert.True(EditSet.Apply(
            [create, EditSetTests.Delete(created), EditSetTests.Modify(deleted, "a", "b")], files, 1000, willBePushed: true).IsValid);
    }

    [Theory]
    [MemberData(nameof(FileAndFolder))]
    public void WithoutPushItIsStillAccepted(string deleted, string created)
    {
        var applied = EditSet.Apply(
            [EditSetTests.Delete(deleted), EditSetTests.Create(created, "x\n")],
            [EditSetTests.Present(deleted, "a\n"), EditSetTests.Missing(created)], 1000);

        Assert.True(applied.IsValid);
        Assert.Equal(2, applied.Changes.Count);
    }

    [Fact]
    public async Task CiRefusalReachesTheImplementerAsFeedback()
    {
        var harness = Script(allowPush: true);
        var run = harness.Queue();

        await harness.ExecuteAsync(run);

        var requests = harness.Client.RequestsOf<ImplementerOutput>();
        Assert.Equal(2, requests.Count);
        Assert.DoesNotContain(requests[0].Messages, m => m.Content.Contains(Rule, StringComparison.Ordinal));
        Assert.Contains(requests[1].Messages, m => m.Content.Contains(Rule, StringComparison.Ordinal));
        var row = harness.Row(run);
        Assert.Equal(AgentRunStatus.Succeeded, row.Status);
        Assert.Equal(PipelineHarness.ExpectedDiff(), row.Proposal!.Patch);
    }

    [Fact]
    public async Task WithoutAgentPushACiFileIsStillProposed()
    {
        var harness = Script(allowPush: false);
        var run = harness.Queue();

        await harness.ExecuteAsync(run);

        Assert.Single(harness.Client.RequestsOf<ImplementerOutput>());
        Assert.Contains("b/" + Workflow, harness.Row(run).Proposal!.Patch, StringComparison.Ordinal);
    }

    /// <summary>The implementer first creates a workflow; if it is asked again, it changes the README.</summary>
    private static PipelineHarness Script(bool allowPush)
    {
        var harness = new PipelineHarness();
        if (allowPush)
        {
            var link = harness.Project.RepositoryLink!;
            var credential = RepositoryCredentialUpdate.Replace(EncryptedSecret.Create("cipher").Value);
            Assert.True(harness.Project.UpdateRepositoryLink(link.Url, link.DefaultBranch, credential, Role.Admin, [], allowAgentPush: true).IsSuccess);
            Assert.True(link.AllowAgentPush && link.HasSuccessfulSync);
        }

        harness.Client
            .Then(PipelineHarness.Plan(filesToChange: ["README", Workflow]))
            .Then(new ImplementerOutput([EditSetTests.Create(Workflow, "on: push\n")], "Added a workflow.", null))
            .Then(PipelineHarness.Edit())
            .Then(PipelineHarness.Pass());
        return harness;
    }
}
