using System.Globalization;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Tests.Agents.Llm;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

/// <summary>
/// 9b F0, C9: the complete rendered calls of a Minimal run (template id, limits, system and user message) compared byte for byte with
/// the golden files next to this test, written from the code before the Full profile existed.
/// </summary>
/// <remarks>There is no update switch on purpose: a difference is a defect of the change, never a reason to rewrite a golden file.</remarks>
public sealed class MinimalPromptGoldenTests
{
    private const int Budget = 60_000;

    private static readonly string[] Names = ["1-planner", "2-implementer", "3-reviewer", "4-implementer-after-bounce", "5-reviewer-after-bounce"];

    private static string Folder => Path.Combine(RepoPaths.Root, "src", "TaskPilot.Domain.Tests", "Agents", "Pipeline", "Goldens", "Minimal");

    [Fact]
    public async Task MinimalPromptsAreUnchanged()
    {
        var harness = new PipelineHarness(description: "The README should greet TaskPilot users.\nKeep <b>one</b> line & nothing else.");
        harness.Files.Files["docs/greeting.md"] = new RepositoryFileState("docs/greeting.md", FileStatus.Present, "# Greeting\n\nHello World!\n");
        harness.Memory.Text = "Latest hand-over to the agent: Please take this one.";
        harness.Client
            .Then(PipelineHarness.Plan(filesToChange: ["README", "docs/greeting.md"]) with { FilesToRead = ["src/app.cs"] })
            .Then(PipelineHarness.Edit(replace: "Hello TaskPilot"))
            .Then(PipelineHarness.Edit())
            .Then(PipelineHarness.Bounce())
            .Then(PipelineHarness.Pass());

        // The default options and the default limits: exactly what a run queued with the Minimal profile uses.
        var run = harness.Queue(Budget);
        await harness.ExecuteAsync(run);

        var row = harness.Row(run);
        Assert.Equal(AgentRunStatus.Succeeded, row.Status);
        Assert.Equal(PipelineProfile.Minimal, row.Limits.Profile);
        Assert.Equal(Names.Length, harness.Client.Requests.Count);
        Assert.Equal(Names.Length, row.Stages.Count);
        for (var i = 0; i < Names.Length; i++)
        {
            var path = Path.Combine(Folder, Names[i] + ".golden.txt");
            var expected = (await File.ReadAllTextAsync(path)).Replace("\r\n", "\n", StringComparison.Ordinal);
            Assert.Equal(expected, Text(row.Stages[i].PromptTemplate, harness.Client.Requests[i].Request));
        }

        // The budget weights reach a prompt only through the sizes asked of the providers, so those are pinned too.
        Assert.Equal([6_600, 15_461, 23_470, 15_375, 23_350], harness.Repository.Requests.Select(r => r.TokenBudget));
        Assert.Equal([2_475, 5_798, 8_801, 5_765, 8_756], harness.Memory.Budgets);

        Assert.Equal("Replace the greeting in the README.", row.Proposal!.Plan);
        Assert.Equal(string.Empty, row.Proposal.DesignNotes);
        Assert.Equal("Tests not executed (container test execution is a later feature)", row.Proposal.TestSummary);
    }

    private static string Text(string? template, LlmRequest request)
    {
        var message = Assert.Single(request.Messages);
        Assert.Equal(LlmMessageRole.User, message.Role);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"template: {template}\nmaxOutputTokens: {request.MaxOutputTokens}\ntimeoutSeconds: {request.Timeout?.TotalSeconds.ToString(CultureInfo.InvariantCulture) ?? "provider"}\ntemperature: {request.Temperature}\n===== system =====\n{request.SystemPrompt}\n===== user =====\n{message.Content}\n");
    }
}
