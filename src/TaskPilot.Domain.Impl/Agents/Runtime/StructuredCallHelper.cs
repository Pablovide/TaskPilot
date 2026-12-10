using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// One structured model call with the retry policy of R3 and the budget guard of R4 (ADR 0118), bound to one run and one
/// provider client. See <see cref="IStructuredCallHelper"/> for the contract; the reasons are the fixed texts of C4.
/// </summary>
public sealed class StructuredCallHelper(
    ILlmClient client,
    IPromptBuilder prompts,
    ITokenEstimator tokens,
    IAgentRunLog log,
    AgentRuntimeOptions options,
    TimeProvider clock,
    StructuredCallHooks hooks) : IStructuredCallHelper
{
    /// <summary>Invalid outputs tolerated after the initial call (R3): the third invalid output escalates.</summary>
    public const int InvalidOutputRetries = 2;

    public async Task<StructuredCallResult<T>> CallAsync<T>(
        AgentRun run,
        PromptPlan plan,
        Func<T, string?> validate,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(validate);

        var retryMessages = new List<LlmMessage>();
        var calls = 0;
        var invalidOutputs = 0;
        var providerRetries = 0;
        var templateRecorded = false;
        string? lastViolation = null;

        while (true)
        {
            // R5: a cancellation request is read afresh between calls.
            await hooks.BeforeCall(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (run.Status != AgentRunStatus.Running)
            {
                throw new InvalidOperationException("A structured call needs a Running run.");
            }

            // R4: estimated prompt + MaxOutputTokens must fit the remaining budget; never call with a non-positive remainder.
            var remaining = (long)run.TokenBudget - run.TokenUsage.Total;
            var allowance = remaining - plan.MaxOutputTokens - retryMessages.Sum(m => (long)tokens.Estimate(m.Content));
            var rendered = allowance > 0 ? prompts.Render(plan, (int)Math.Min(allowance, int.MaxValue)) : null;
            if (rendered is null)
            {
                return StructuredCallResult.Terminal<T>(TokenBudgetOutcome(), calls);
            }

            if (!templateRecorded)
            {
                // R3: the template id and version are recorded on the run (committed with each attempt's usage).
                _ = run.RecordPromptTemplate(plan.Template.ToString());
                templateRecorded = true;
            }

            var request = retryMessages.Count == 0
                ? rendered.Request
                : rendered.Request with { Messages = [.. rendered.Request.Messages, .. retryMessages] };
            request = request with { Timeout = plan.Timeout };
            calls++;
            // Prompts and outputs go only to Detail (Debug, Development only, R6); never to the Information line.
            log.Detail(run.Id, "prompt", PromptText(request));

            var started = clock.GetTimestamp();
            var result = await client.CompleteAsync<T>(request, cancellationToken);
            var latency = clock.GetElapsedTime(started);

            (TokenUsage? usage, string? model, string? rawText) = result.IsSuccess
                ? (result.Completion.Usage, result.Completion.Model, result.Completion.RawText)
                : (result.Failure.Usage, result.Failure.Model, result.Failure.RawText);
            if (rawText is not null)
            {
                log.Detail(run.Id, "output", rawText);
            }

            // C3/C8: every attempt's usage is added (success or not) and committed at once, so a crash never loses spent tokens.
            // The commit ignores the call's token: usage spent before a cancellation is kept (R5).
            // Review 1 R1-04: the commit writes only the run row (template, usage, model) and never the handler's staged work.
            var overrun = false;
            var at = hooks.Now();
            var cost = result.IsSuccess ? result.Completion.ReportedCostUsd : result.Failure.ReportedCostUsd;
            // A cost reported without token counts is still spent money (ADR 0147).
            usage ??= cost is null ? null : TokenUsage.Zero;
            if (usage is not null)
            {
                overrun = run.AddUsage(usage, model, cost, at).IsFailure && run.Status == AgentRunStatus.Escalated;
            }

            await hooks.CommitRun(new RunUsageCommit(plan.Template.ToString(), usage, model, at, cost), CancellationToken.None);

            var step = Classify(run.Kind, result, validate, ref providerRetries);
            var outcomeClass = overrun ? AgentCallOutcome.TokenBudgetExceeded : step.Outcome;
            // Review 1 R1-11: the provider call of this structured call (1..n) and the run attempt are separate fields, so the
            // calls of a re-executed run can be told apart.
            log.LlmCall(run.Id, run.Attempt, calls, model, usage, latency, outcomeClass.ToString());

            if (overrun)
            {
                // The domain escalated the run (C3); the executor sees it terminal and only keeps what is committed.
                return StructuredCallResult.Terminal<T>(TokenBudgetOutcome(), calls);
            }

            if (step.Outcome == AgentCallOutcome.Success)
            {
                return StructuredCallResult.Success(result.Completion.Value, calls);
            }

            if (step.RetryDetail is { } detail)
            {
                invalidOutputs++;
                lastViolation = step.Outcome == AgentCallOutcome.InvalidOutput ? "The output did not match the schema." : Summarize(detail);
                if (invalidOutputs > InvalidOutputRetries)
                {
                    return StructuredCallResult.Terminal<T>(
                        AgentRunOutcome.Escalated(EscalationKind.Blocked, AgentRunReasons.InvalidOutput).WithDetail(lastViolation), calls);
                }

                retryMessages.Add(new LlmMessage(LlmMessageRole.User, RetryMessage(detail)));
                continue;
            }

            if (step.Backoff is { } backoff)
            {
                await hooks.Delay(backoff, cancellationToken);
                continue;
            }

            return StructuredCallResult.Terminal<T>(step.Terminal!, calls);
        }
    }

    /// <summary>The user message appended after an invalid output. It carries the error, never the rejected model text.</summary>
    public static string RetryMessage(string detail) =>
        $"Your previous answer was rejected: {detail.Trim()} Answer again with only a JSON object that matches the requested schema.";

    // C15: the first line of a violation (inside its section when it has one), without control characters. Violations are fixed
    // texts except an edit's path; closest lines and other hints are never part of it.
    private static string Summarize(string violation)
    {
        var line = violation.Split('\n').FirstOrDefault(l => !l.StartsWith("<section", StringComparison.Ordinal)) ?? string.Empty;
        line = line.Replace("&lt;", "<", StringComparison.Ordinal).Replace("&gt;", ">", StringComparison.Ordinal)
            .Replace("&amp;", "&", StringComparison.Ordinal);
        return new string([.. line.Where(c => !char.IsControl(c))]).TrimEnd('.');
    }

    private static string PromptText(LlmRequest request) =>
        "SYSTEM:\n" + request.SystemPrompt
        + string.Concat(request.Messages.Select(m => $"\n{m.Role.ToString().ToUpperInvariant()}:\n{m.Content}"));

    private static AgentRunOutcome TokenBudgetOutcome() =>
        AgentRunOutcome.Escalated(EscalationKind.TokenBudget, AgentRunReasons.TokenBudgetExceeded);

    private Step Classify<T>(AgentRunKind kind, LlmResult<T> result, Func<T, string?> validate, ref int providerRetries)
    {
        if (result.IsSuccess)
        {
            // The parsed value is model output (untrusted); the handler's rules count as InvalidOutput (R7).
            var violation = validate(result.Completion.Value);
            return violation is null
                ? new Step(AgentCallOutcome.Success, null, null, null)
                : new Step(AgentCallOutcome.ValidationFailed, string.IsNullOrWhiteSpace(violation) ? "The output broke a rule." : violation, null, null);
        }

        // C15, C16: a timeout is reported as one and not retried (a retry would spend the run timeout). DECISION: a Pipeline run
        // escalates Blocked (a human sees it and retries); an analyst run, which has no escalation flow, fails.
        if (result.Failure.IsTimeout)
        {
            return new Step(
                AgentCallOutcome.ProviderTimeout,
                null,
                null,
                kind == AgentRunKind.Pipeline
                    ? AgentRunOutcome.Escalated(EscalationKind.Blocked, AgentRunReasons.ProviderTimeout)
                    : AgentRunOutcome.Failed(AgentRunReasons.ProviderTimeout));
        }

        var code = result.Failure.Error.Code;
        if (code == LlmErrors.InvalidOutput.Code)
        {
            var detail = result.Failure.Detail;
            return new Step(
                AgentCallOutcome.InvalidOutput,
                string.IsNullOrWhiteSpace(detail) ? "The output did not match the schema." : $"The output did not match the schema at {detail}.",
                null,
                null);
        }

        if (code == LlmErrors.ProviderUnavailable.Code || code == LlmErrors.RateLimited.Code)
        {
            var unavailable = code == LlmErrors.ProviderUnavailable.Code;
            var outcome = unavailable ? AgentCallOutcome.ProviderUnavailable : AgentCallOutcome.RateLimited;
            if (providerRetries < options.ProviderRetryDelays.Count)
            {
                return new Step(outcome, null, options.ProviderRetryDelays[providerRetries++], null);
            }

            return new Step(
                outcome,
                null,
                null,
                AgentRunOutcome.Failed(unavailable ? AgentRunReasons.ProviderUnavailable : AgentRunReasons.RateLimited));
        }

        if (code == LlmErrors.ModelNotAvailable.Code)
        {
            return new Step(AgentCallOutcome.ModelNotAvailable, null, null, AgentRunOutcome.Failed(AgentRunReasons.ModelNotAvailable));
        }

        if (code == LlmErrors.ContextTooLarge.Code)
        {
            return new Step(AgentCallOutcome.ContextTooLarge, null, null, AgentRunOutcome.Failed(AgentRunReasons.ContextTooLarge));
        }

        // Claude Code CLI provider (lead, phase 5): specific reasons so the panel says what to fix; no retry (they are not transient).
        var specific = code == LlmErrors.AuthenticationFailed.Code ? AgentRunReasons.AuthenticationFailed
            : code == LlmErrors.ProviderNotInstalled.Code ? AgentRunReasons.ProviderNotInstalled
            : code == LlmErrors.BudgetExceeded.Code ? AgentRunReasons.BudgetExceeded
            : null;
        if (specific is not null)
        {
            return new Step(AgentCallOutcome.ProviderCannotRun, null, null, AgentRunOutcome.Failed(specific));
        }

        // ProviderNotSupportedYet, InvalidRequest and anything unknown fail at once (C4).
        return new Step(AgentCallOutcome.ProviderCannotRun, null, null, AgentRunOutcome.Failed(AgentRunReasons.ProviderCannotRun));
    }

    private sealed record Step(AgentCallOutcome Outcome, string? RetryDetail, TimeSpan? Backoff, AgentRunOutcome? Terminal);
}
