using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// One structured model call with the retry policy of R3 and the budget guard of R4, bound to one run and one provider client.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Before each attempt: renders the plan within <c>remaining budget - MaxOutputTokens</c>; a plan that does not fit ends with
/// <c>Escalated(TokenBudget, AgentRunReasons.TokenBudgetExceeded)</c> and no call is made.</item>
/// <item>One initial call plus up to two retries on <c>Llm.InvalidOutput</c> or a <paramref name="validate"/> message (the error is
/// appended as a new user message), then <c>Escalated(Blocked, AgentRunReasons.InvalidOutput)</c>.</item>
/// <item><c>Llm.ProviderUnavailable</c> / <c>Llm.RateLimited</c>: at most two retries with the backoff of
/// <c>AgentRuntimeOptions.ProviderRetryDelays</c>, then <c>Failed</c>; <c>ModelNotAvailable</c>, <c>ContextTooLarge</c>,
/// <c>ProviderNotSupportedYet</c> and <c>InvalidRequest</c> fail at once (reasons of <see cref="AgentRunReasons"/>).</item>
/// <item>Every attempt's usage and model are added to the run (<c>AgentRun.AddUsage</c>), success or not, and the helper commits
/// the run (<c>IUnitOfWork</c>) after each attempt so a crash never loses spent tokens. An overrun escalates the run inside the
/// domain; the helper then returns that same Escalated outcome.</item>
/// <item><paramref name="validate"/> receives the parsed value, which is model output and untrusted; it returns null when the
/// value satisfies the handler's rules, or a short message for the retry (never shown to users).</item>
/// <item>Prompts and model output are logged at Debug only (Development); Information logs carry run id, attempt, model, tokens,
/// latency and outcome class. Cancellation propagates as <see cref="OperationCanceledException"/>.</item>
/// </list>
/// </remarks>
public interface IStructuredCallHelper
{
    Task<StructuredCallResult<T>> CallAsync<T>(
        AgentRun run,
        PromptPlan plan,
        Func<T, string?> validate,
        CancellationToken cancellationToken);
}
