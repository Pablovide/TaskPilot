# ADR 0118 - Structured call helper: retries, backoff, usage accounting and logging

- Status: Accepted
- Date: 2026-12-03
- Implements: R3, R6, R7, C3, C4 of task 3.6 (`docs/orchestration/analyst-agent/contract.md`)
- Relates to: [0094](0094-provider-neutral-llm-client-contract.md), [0096](0096-activity-model-cost-and-pricing-port.md),
  [0115](0115-agent-runtime-abstractions.md), [0116](0116-agent-run-executor-delivery-and-recovery.md),
  [0117](0117-prompt-builder-sections-and-budgets.md)
- Amended by: [0140](0140-tolerant-edit-matching-and-retry-feedback.md) (timeouts are not retried; failure detail)

## Context

Handlers ask the model for a JSON object matching a schema. Models return invalid JSON, providers go down, and every attempt
costs tokens that must be counted against the run's budget even when the attempt fails. Each handler doing this itself would
duplicate the policy and the accounting.

## Decision

`StructuredCallHelper.CallAsync<T>(run, plan, validate, ct)` (`IStructuredCallHelper`, created by the executor per run) loops over
attempts:

1. **Before the call:** the `BeforeCall` hook (the cancellation check, ADR 0116) runs; then the allowance is
   `remaining budget - MaxOutputTokens - tokens of the retry messages`. An allowance of 0 or less, or a prompt that cannot be
   rendered within it (ADR 0117), ends the call `Escalated(TokenBudget)` without calling the model.
2. **The call:** the first attempt records the template id on the run. The client gets the rendered request plus the retry
   messages so far.
3. **Accounting, every attempt:** `run.AddUsage(usage, model, now)` and then the `CommitRun` hook, which saves the run through the
   executor's session with `CancellationToken.None` (usage is committed even when the run is being cancelled, so tokens are never
   lost). An attempt that reports no usage still commits.
4. **Overrun:** when usage pushed the run over its budget, the helper escalates `TokenBudget` (the run is already terminal; the
   executor leaves it so).
5. **Classification:**
   - Parsed and `validate` returns null: success.
   - Invalid output, or `validate` returns a message: retried up to `InvalidOutputRetries` (2) times; the next request appends
     a user message "Your previous answer was rejected: {error} Answer again with only a JSON object that matches the requested
     schema." The rejected model text is never sent back. After the third invalid output:
     `Escalated(Blocked, "The model output was invalid after 3 attempts.")`.
   - `ProviderUnavailable` / `RateLimited`: retried after `Agents__ProviderRetryDelaysSeconds` (2 s, 8 s) via the `Delay` hook
     (TimeProvider in production), then `Failed` with the provider reason.
   - `ModelNotAvailable`, `ContextTooLarge`: `Failed` at once with their reasons. Anything else: `Failed("The AI provider cannot
     run this request.")`.
6. **Cancellation** propagates as `OperationCanceledException`; the executor maps it (ADR 0116).

### Logging (R6)

Through `IAgentRunLog` only (Domain.Impl has no logging package):

- One `LlmCall(runId, attempt, model, usage, latency, outcome)` per model call at Information. `attempt` is the number of that
  call within this structured call (1-3), not the run attempt (DECISION).
- Prompt text and raw output go to `Detail(runId, "prompt"|"output", text)`, which the adapter writes at Debug and only in
  Development. Nothing else carries user, repository or model text, and secrets never enter a prompt.

### Hooks

`StructuredCallHooks(Now, CommitRun, BeforeCall, Delay)` keep the helper free of the clock, the unit of work and the watcher, so
it is tested with a manual clock, a counting commit and recorded delays.

## Consequences

- Token usage in `AgentRuns` is exact per attempt, including failed ones, which is what G6 and the cost column need.
- A handler writes no retry or accounting logic; it only provides the plan and the business validation.
- A model that keeps failing costs at most 3 calls per structured call.

## Options considered (rejected)

- Sending the rejected output back to the model: it puts unvalidated model text in the next prompt and costs more tokens.
- Committing usage only at the end of the run: a crash or cancellation would lose it and the budget would be wrong.
- Retrying `ContextTooLarge` with a smaller prompt: the builder already fits the budget; a provider window smaller than the
  configured budget is a configuration error to surface.

## Amendment - review 1 fixes (2026-12-03, R1-04, R1-11)

- The `CommitRun` hook takes a `RunUsageCommit(template, usage, model, at)`; the executor's implementation writes only the run
  row in a scope of its own (ADR 0116), never the handler's unit of work.
- `IAgentRunLog.LlmCall(runId, runAttempt, callNumber, model, usage, latency, outcome)`: the call number inside the structured
  call and the run attempt are separate fields; the line reads `LLM call run {id} call {n} run attempt {a} ...`, so the calls of
  a recovered run (attempt 2) can be told apart from the first execution's. Replaces the DECISION on `attempt` above.
