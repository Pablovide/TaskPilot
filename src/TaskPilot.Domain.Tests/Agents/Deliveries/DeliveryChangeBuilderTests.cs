using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Pipeline.Edits;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tests.Agents.Pipeline;

namespace TaskPilot.Domain.Tests.Agents.Deliveries;

/// <summary>The proposal of a real pipeline run, turned into the changes of a commit.</summary>
public sealed class DeliveryChangeBuilderTests
{
    private readonly PipelineHarness harness = new();

    private async Task<AgentRun> RunAsync(params ProposedEdit[] edits)
    {
        harness.Client
            .Then(PipelineHarness.Plan(filesToChange: [.. edits.Select(e => e.Path).Distinct()]))
            .Then(new ImplementerOutput(edits, "Changed.", null))
            .Then(PipelineHarness.Pass());
        var run = harness.Queue();
        await harness.ExecuteAsync(run);
        var row = harness.Row(run);
        Assert.Equal(AgentRunStatus.Succeeded, row.Status);
        return row;
    }

    private Task<Result<IReadOnlyList<DeliveryChange>>> BuildAsync(AgentRun run) =>
        new DeliveryChangeBuilder(harness.Files, harness.Options).BuildAsync(run, harness.Project.Id, CancellationToken.None);

    private static void AssertFailure(AgentDeliveryFailure expected, Result<IReadOnlyList<DeliveryChange>> result)
    {
        Assert.True(result.IsFailure);
        Assert.True(AgentDeliveryFailures.TryGetFailure(result.Error, out var failure));
        Assert.Equal(expected, failure);
    }

    [Fact]
    public async Task TheNetChangesComeInTheOrderOfThePatch()
    {
        harness.Files.Files["old.txt"] = new RepositoryFileState("old.txt", FileStatus.Present, "old\r\n");
        var run = await RunAsync(
            EditSetTests.Create("src/new.txt", "one\r\n"),
            EditSetTests.Modify("README", "Hello World!", "Hello"),
            EditSetTests.Delete("old.txt"),
            EditSetTests.Modify("README", "Hello", "Hello TaskPilot!"));
        harness.Files.Reads.Clear();

        var result = await BuildAsync(run);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Equal(
            [
                new DeliveryChange("src/new.txt", EditKind.Create, null, "one\r\n"),
                new DeliveryChange("README", EditKind.Modify, "Hello World!\n", "Hello TaskPilot!\n"),
                new DeliveryChange("old.txt", EditKind.Delete, "old\r\n", null),
            ],
            result.Value);
        var read = Assert.Single(harness.Files.Reads);
        Assert.Equal(PipelineHarness.DefaultCommit, read.Commit);
        Assert.Equal(["src/new.txt", "README", "old.txt"], read.Paths);
    }

    [Theory]
    [InlineData("Hello World!\nAnother line\n")] // the edits still apply, but the diff has more context
    [InlineData("Something else\n")] // the edits no longer apply
    public async Task ABaseWithOtherContentIsAPatchMismatch(string content)
    {
        var run = await RunAsync(EditSetTests.Modify("README", "Hello World!", "Hello TaskPilot!"));
        harness.Files.Files["README"] = new RepositoryFileState("README", FileStatus.Present, content);

        AssertFailure(AgentDeliveryFailure.PatchMismatch, await BuildAsync(run));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("[null]")]
    [InlineData("[{\"path\":null,\"kind\":\"delete\"}]")]
    public async Task UnreadableStoredEditsAreAPatchMismatch(string json)
    {
        var run = await RunAsync(EditSetTests.Modify("README", "Hello World!", "Hello TaskPilot!"));
        typeof(ChangeProposal).GetProperty(nameof(ChangeProposal.EditsJson))!.SetValue(run.Proposal, json);

        AssertFailure(AgentDeliveryFailure.PatchMismatch, await BuildAsync(run));
    }

    [Fact]
    public async Task ARunWithoutAProposalIsAPatchMismatch() =>
        AssertFailure(AgentDeliveryFailure.PatchMismatch, await BuildAsync(harness.Queue()));

    [Fact]
    public async Task AGoneBaseIsBaseNotAvailable()
    {
        var run = await RunAsync(EditSetTests.Modify("README", "Hello World!", "Hello TaskPilot!"));

        var result = await new DeliveryChangeBuilder(new LostClone(), harness.Options)
            .BuildAsync(run, harness.Project.Id, CancellationToken.None);

        AssertFailure(AgentDeliveryFailure.BaseNotAvailable, result);
    }

    [Fact]
    public async Task ACiFileOfARunThatStartedWithoutPushIsRefused()
    {
        var run = await RunAsync(EditSetTests.Create(".github/workflows/build.yml", "on: push\n"));

        AssertFailure(AgentDeliveryFailure.CiFileRefused, await BuildAsync(run));
    }

    private sealed class LostClone : IRepositoryFileReader
    {
        public Task<Result<RepositoryBase>> ResolveBaseAsync(
            ProjectId project, TaskPilot.Domain.Common.ValueObjects.BranchName? workingBranch, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<IReadOnlyList<RepositoryFileState>>> ReadAsync(
            ProjectId project, string commit, IReadOnlyList<string> paths, int maxBytesPerFile, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Failure<IReadOnlyList<RepositoryFileState>>(ProjectErrors.RepositoryNotSynced));
    }
}
