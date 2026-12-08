using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Infrastructure.Ai.ClaudeCode;
using TaskPilot.Infrastructure.Processes;
using Xunit.Abstractions;

namespace TaskPilot.Api.Tests.Infrastructure.Ai.ClaudeCode;

/// <summary>Skipped unless <c>TASKPILOT_CLAUDE_CODE_TOKEN</c> is set (opt-in, spends money or subscription quota).</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LiveClaudeCodeFactAttribute : FactAttribute
{
    public const string TokenVariable = "TASKPILOT_CLAUDE_CODE_TOKEN";

    public const string CredentialVariable = "TASKPILOT_CLAUDE_CODE_CREDENTIAL";

    public LiveClaudeCodeFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TokenVariable)))
        {
            Skip = $"Set {TokenVariable} (and {CredentialVariable}=oauth|apikey) to run the live Claude Code tests.";
        }
    }
}

[Trait("Category", "LiveClaudeCode")]
public class LiveClaudeCodeTests(ITestOutputHelper output)
{
    private async Task Run<T>(string system, string prompt)
    {
        var kind = string.Equals(
            Environment.GetEnvironmentVariable(LiveClaudeCodeFactAttribute.CredentialVariable), "apikey", StringComparison.OrdinalIgnoreCase)
            ? CredentialKind.ApiKey
            : CredentialKind.OAuthToken;
        var options = new ClaudeCodeOptions { WorkRoot = Path.Combine(Path.GetTempPath(), "taskpilot-cc-live") };
        using var slots = new SemaphoreSlim(1, 1);
        var client = new ClaudeCodeLlmClient(
            "haiku", Environment.GetEnvironmentVariable(LiveClaudeCodeFactAttribute.TokenVariable)!.Trim(), kind, null, options,
            new ProcessRunner(), slots, false, NullLogger<ClaudeCodeLlmClient>.Instance);
        var request = new LlmRequest(system, [new LlmMessage(LlmMessageRole.User, prompt)], LlmOutputSchemas.For<T>(), 1000, 0f);

        var watch = Stopwatch.StartNew();
        var result = await client.CompleteAsync<T>(request, CancellationToken.None);

        var usage = result.IsSuccess ? result.Completion.Usage : result.Failure.Usage;
        var cost = result.IsSuccess ? result.Completion.ReportedCostUsd : result.Failure.ReportedCostUsd;
        output.WriteLine(
            $"{typeof(T).Name}: {(result.IsSuccess ? "OK" : result.Error.Code)} tokens={usage?.Input}/{usage?.Output} latencyMs={watch.ElapsedMilliseconds} costUsd={cost}");
        Assert.True(result.IsSuccess, result.IsFailure ? $"{result.Error.Code}: {result.Failure.Detail}" : null);
    }

    [LiveClaudeCodeFact]
    public Task LiveAnalystOutputParses() => Run<AnalystOutput>(
        "You refine task descriptions.", "Task: 'Add a logout button to the header'. Is it ready?");

    [LiveClaudeCodeFact]
    public Task LivePlannerOutputParses() => Run<PlannerOutput>(
        "You plan software tasks.", "Task: 'Add a logout button to the header'. Write a three-step plan.");

    [LiveClaudeCodeFact]
    public Task LiveImplementerOutputParses() => Run<ImplementerOutput>(
        "You write edits.", "Change the line 'int x = 1;' to 'int count = 1;' in a.cs.");

    [LiveClaudeCodeFact]
    public Task LiveReviewerOutputParses() => Run<ReviewerOutput>(
        "You review patches.", "Review this patch: renames x to count. It looks correct.");

    [LiveClaudeCodeFact]
    public Task LiveConnectionProbeParses() => Run<ConnectionProbeOutput>(
        "You are a connectivity probe.", "Reply with the JSON object {\"ok\": true}.");
}
