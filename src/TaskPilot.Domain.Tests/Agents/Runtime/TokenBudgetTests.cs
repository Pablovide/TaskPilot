using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Tests.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Runtime;

/// <summary>R4, C3: estimate + MaxOutputTokens must fit the remaining budget; repository context shrinks first, then the
/// conversation; otherwise the run escalates with TokenBudget and no call is made; an overrun keeps its usage and escalates.</summary>
public class TokenBudgetTests
{
    private const int MaxOutput = 100;

    private readonly RuntimeHarness _h = new();

    private static string Lines(string prefix, int count) =>
        string.Join("\n", Enumerable.Range(1, count).Select(i => $"{prefix} line {i:D3} with some filler text"));

    private PromptPlan Plan() => _h.Prompts.CreatePlan(
        RuntimeHarness.Template,
        [
            new PromptSection(PromptSectionNames.Task, "Fix the login form", 100, null, true),
            new PromptSection(PromptSectionNames.Conversation, Lines("comment", 40), 2_000, 2, true),
            new PromptSection(PromptSectionNames.RepositoryContext, Lines("file", 40), 2_000, 1, true),
        ],
        RuntimeHarness.Schema,
        MaxOutput,
        0.2f);

    private int FullPromptTokens() => _h.Prompts.Render(Plan(), int.MaxValue)!.EstimatedPromptTokens;

    private int SectionTokens(string name)
    {
        var plan = Plan();
        var section = plan.Sections.Single(s => s.Name == name);
        return _h.Tokens.Estimate(section.Content);
    }

    private async Task<(StructuredCallResult<TestOutput> Result, AgentRun Run)> CallWithBudgetAsync(int budget)
    {
        var run = _h.Running(budget: budget);
        _h.Client.ThenReturn(ScriptedLlmClient.Ok(input: 1, output: 1));
        var result = await _h.Helper().CallAsync<TestOutput>(run, Plan(), _ => null, CancellationToken.None);
        return (result, run);
    }

    [Fact]
    public async Task RepositoryShrunkFirst()
    {
        // Short by a quarter of the repository section: shrinking it alone is enough.
        var budget = FullPromptTokens() + MaxOutput - (SectionTokens(PromptSectionNames.RepositoryContext) / 4);

        var (result, _) = await CallWithBudgetAsync(budget);

        Assert.True(result.IsSuccess);
        var user = Assert.Single(_h.Client.Requests).Messages[0].Content;
        Assert.Contains(PromptBuilder.TruncatedMarker, user, StringComparison.Ordinal);
        Assert.Contains("comment line 001", user, StringComparison.Ordinal);
        Assert.DoesNotContain(PromptBuilder.EarlierTruncatedMarker, user, StringComparison.Ordinal);
        var rendered = _h.Prompts.Render(Plan(), budget - MaxOutput)!;
        Assert.Equal([PromptSectionNames.RepositoryContext], rendered.ShrunkSections);
    }

    [Fact]
    public async Task ConversationShrunkSecond()
    {
        // Short by more than the whole repository section: the conversation has to give the rest, from its oldest entries.
        var budget = FullPromptTokens() + MaxOutput - SectionTokens(PromptSectionNames.RepositoryContext)
            - (SectionTokens(PromptSectionNames.Conversation) / 3);

        var (result, _) = await CallWithBudgetAsync(budget);

        Assert.True(result.IsSuccess);
        var user = Assert.Single(_h.Client.Requests).Messages[0].Content;
        Assert.Contains("<section name=\"repository-context\"></section>", user, StringComparison.Ordinal);
        Assert.Contains(PromptBuilder.EarlierTruncatedMarker, user, StringComparison.Ordinal);
        Assert.DoesNotContain("comment line 001", user, StringComparison.Ordinal);
        Assert.Contains("comment line 040", user, StringComparison.Ordinal);
        var rendered = _h.Prompts.Render(Plan(), budget - MaxOutput)!;
        Assert.Equal([PromptSectionNames.RepositoryContext, PromptSectionNames.Conversation], rendered.ShrunkSections);
        Assert.True(rendered.EstimatedPromptTokens <= budget - MaxOutput);
    }

    [Fact]
    public async Task EscalatesWhenNothingFits()
    {
        // The task section is never shrunk, so a budget below the system prompt plus the task cannot fit.
        var (result, run) = await CallWithBudgetAsync(MaxOutput + 20);

        Assert.False(result.IsSuccess);
        Assert.Equal(0, result.Attempts);
        Assert.Equal(EscalationKind.TokenBudget, result.Outcome.EscalationKind);
        Assert.Equal("The run would exceed its token budget.", result.Outcome.Reason);
        Assert.Empty(_h.Client.Requests);
        Assert.Equal(AgentRunStatus.Running, run.Status);
    }

    [Fact]
    public async Task NeverCallsWithNonPositiveRemainder()
    {
        var run = _h.Running(budget: 1_000);
        Assert.True(run.AddUsage(RunTestData.Usage(900, 100), _h.Now()).IsSuccess);

        var result = await _h.Helper().CallAsync<TestOutput>(run, Plan(), _ => null, CancellationToken.None);

        Assert.Equal(EscalationKind.TokenBudget, result.Outcome.EscalationKind);
        Assert.Empty(_h.Client.Requests);

        // A remainder that only covers MaxOutputTokens leaves no room for a prompt either.
        var tight = _h.Running(budget: MaxOutput);
        var second = await _h.Helper().CallAsync<TestOutput>(tight, Plan(), _ => null, CancellationToken.None);
        Assert.Equal(EscalationKind.TokenBudget, second.Outcome.EscalationKind);
        Assert.Empty(_h.Client.Requests);
    }

    [Fact]
    public async Task OverrunAddsUsageAndEscalates()
    {
        var budget = FullPromptTokens() + MaxOutput + 50;
        var run = _h.Running(budget: budget);
        _h.Client.ThenReturn(ScriptedLlmClient.Ok(input: budget, output: 500));

        var result = await _h.Helper().CallAsync<TestOutput>(run, Plan(), _ => null, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(EscalationKind.TokenBudget, result.Outcome.EscalationKind);
        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(budget + 500, run.TokenUsage.Total);
        Assert.Equal(1, _h.Store.Commits);
        Assert.Equal("TokenBudgetExceeded", Assert.Single(_h.Log.Calls).Outcome);
    }

    [Fact]
    public async Task OverrunInsideTheExecutorEndsEscalatedWithUsageKept()
    {
        var budget = FullPromptTokens() + MaxOutput + 50;
        _h.Client.ThenReturn(ScriptedLlmClient.Ok(input: budget, output: 1));
        _h.Handle(async (context, token) =>
        {
            var result = await context.Calls.CallAsync<TestOutput>(context.Run, Plan(), _ => null, token);
            return result.IsSuccess ? AgentRunOutcome.Succeeded() : result.Outcome;
        });
        var run = _h.Queue(budget: budget);

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run));
        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(EscalationKind.TokenBudget, run.EscalationKind);
        Assert.Equal(budget + 1, run.TokenUsage.Total);
    }
}
