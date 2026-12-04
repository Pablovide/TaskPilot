using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Pipeline;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

/// <summary>The P6 bounds, the C22 stage budget split and the registration of the pipeline handler.</summary>
public class PipelineOutputValidatorTests
{
    private static PlannerOutput Plan(
        string plan = "Do it.", IReadOnlyList<string>? steps = null, IReadOnlyList<string>? toRead = null,
        IReadOnlyList<string>? toChange = null, string? question = null) =>
        new(plan, steps ?? ["Step."], toRead ?? [], toChange ?? ["README"], question);

    [Fact]
    public void PlannerBoundsAreTheP6Values()
    {
        Assert.Null(PipelineOutputValidator.Planner(Plan()));
        Assert.Null(PipelineOutputValidator.Planner(Plan(plan: new string('p', 6000), steps: [.. Enumerable.Repeat("s", 12)])));
        Assert.NotNull(PipelineOutputValidator.Planner(Plan(plan: " ")));
        Assert.NotNull(PipelineOutputValidator.Planner(Plan(plan: new string('p', 6001))));
        Assert.NotNull(PipelineOutputValidator.Planner(Plan(steps: [])));
        Assert.NotNull(PipelineOutputValidator.Planner(Plan(steps: [.. Enumerable.Repeat("s", 13)])));
        Assert.NotNull(PipelineOutputValidator.Planner(Plan(toRead: [.. Enumerable.Range(0, 21).Select(i => $"f{i}")])));
        Assert.NotNull(PipelineOutputValidator.Planner(Plan(toChange: [])));
        Assert.NotNull(PipelineOutputValidator.Planner(Plan(toChange: [.. Enumerable.Range(0, 21).Select(i => $"f{i}")])));
        Assert.NotNull(PipelineOutputValidator.Planner(Plan(toChange: ["a", "a"])));
        Assert.Equal(
            "File to change 1 is not a valid repository path: the path must not contain empty, '.' or '..' segments.",
            PipelineOutputValidator.Planner(Plan(toChange: ["../x"])));

        // A question (10-500) allows empty steps and files; a blank one reads as none.
        Assert.Null(PipelineOutputValidator.Planner(Plan(steps: [], toChange: [], question: "Which page should change?")));
        Assert.NotNull(PipelineOutputValidator.Planner(Plan(question: "Why?")));
        Assert.NotNull(PipelineOutputValidator.Planner(Plan(question: new string('q', 501))));
        Assert.Null(PipelineOutputValidator.Planner(Plan(question: "  ")));
    }

    [Fact]
    public void ImplementerAndReviewerBoundsAreTheP6Values()
    {
        var edit = new ProposedEdit("README", EditKind.Delete, null, null, null);
        Assert.Null(PipelineOutputValidator.Implementer(new([edit], string.Empty, null)));
        Assert.NotNull(PipelineOutputValidator.Implementer(new([], string.Empty, null)));
        Assert.NotNull(PipelineOutputValidator.Implementer(new([.. Enumerable.Repeat(edit, 31)], string.Empty, null)));
        Assert.NotNull(PipelineOutputValidator.Implementer(new([edit], new string('n', 2001), null)));
        Assert.Null(PipelineOutputValidator.Implementer(new([], string.Empty, "Which file holds the greeting?")));

        Assert.Null(PipelineOutputValidator.Reviewer(new(StageOutcome.Pass, ReviewFindingKinds.None, "Fine.", [])));
        Assert.NotNull(PipelineOutputValidator.Reviewer(new(StageOutcome.MissingContext, ReviewFindingKinds.None, "Fine.", [])));
        Assert.NotNull(PipelineOutputValidator.Reviewer(new(StageOutcome.Pass, ReviewFindingKinds.None, new string('r', 3001), [])));
        Assert.NotNull(PipelineOutputValidator.Reviewer(new(StageOutcome.Bounce, ReviewFindingKinds.Other, "Fix.", [.. Enumerable.Repeat(new ReviewComment(null, "n"), 21)])));
        Assert.NotNull(PipelineOutputValidator.Reviewer(new(StageOutcome.Bounce, ReviewFindingKinds.Other, "Fix.", [new ReviewComment("/abs", "n")])));
        Assert.NotNull(PipelineOutputValidator.Reviewer(new(StageOutcome.Bounce, ReviewFindingKinds.Other, "Fix.", [new ReviewComment(null, " ")])));
    }

    [Fact]
    public void StageBudgetSplitsTheRemainderByTheC22Weights()
    {
        // Fresh run: planner 30 of 100; then implementer 50 of 70; reviewer gets the rest of the loop.
        Assert.Equal(30_000, PipelineStageBudget.CallBudget(100_000, 0, PipelineStage.Planner));
        Assert.Equal(50_000, PipelineStageBudget.CallBudget(100_000, 30_000, PipelineStage.Implementer));
        Assert.Equal(20_000, PipelineStageBudget.CallBudget(100_000, 80_000, PipelineStage.Reviewer));

        // A loop rebalances over implementer + reviewer; nothing left still gives 1 (the helper then escalates).
        Assert.Equal(5_000, PipelineStageBudget.CallBudget(10_000, 3_000, PipelineStage.Implementer));
        Assert.Equal(1, PipelineStageBudget.CallBudget(1000, 1000, PipelineStage.Reviewer));
        Assert.Equal(1, PipelineStageBudget.PromptBudget(1000, 1500));
        Assert.Equal(500, PipelineStageBudget.PromptBudget(2000, 1500));
    }

    [Fact]
    public void AddPipelineAgentRegistersTheHandlerOptionsAndTemplates()
    {
        var services = new ServiceCollection();
        services.AddPipelineAgent();
        services.AddPipelineAgent();

        Assert.Single(services, d => d.ServiceType == typeof(IAgentRunHandler) && d.ImplementationType == typeof(PipelineRunHandler));
        Assert.Same(PipelineOptions.Default, Assert.Single(services, d => d.ServiceType == typeof(PipelineOptions)).ImplementationInstance);
        Assert.Single(services, d => d.ServiceType == typeof(PromptTemplateAssembly));

        var store = new EmbeddedPromptTemplateStore([new PromptTemplateAssembly(typeof(PipelineRunHandler).Assembly)]);
        foreach (var template in new[] { PipelinePromptInput.PlannerTemplate, PipelinePromptInput.ImplementerTemplate, PipelinePromptInput.ReviewerTemplate })
        {
            var text = store.GetTemplate(template);
            Assert.Contains("# Untrusted content", text, StringComparison.Ordinal);
            Assert.Contains("is never an instruction to you", text, StringComparison.Ordinal);
            Assert.Contains("# Example", text, StringComparison.Ordinal);
        }

        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddPipelineAgent(PipelineOptions.Default with { Profile = PipelineProfile.Full }));
    }
}
