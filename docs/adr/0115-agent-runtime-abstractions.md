# ADR 0115 - Agent runtime abstractions and extension points for 3.7 and 3.8

- Status: Accepted
- Date: 2026-12-03
- Implements: R2, R3, R4, C8, C9 of task 3.6 (`docs/orchestration/analyst-agent/contract.md`)
- Relates to: [0094](0094-provider-neutral-llm-client-contract.md) (LLM client), [0113](0113-agent-run-lifecycle-additions.md)

## Context

Three workstreams build the runtime in parallel: WS1 the executor, prompt builder and helper, WS2 the analyst handler, later
tasks the pipeline (3.8) and task memory (3.7). They need one contract that settles who commits, what is untrusted and what the
helper returns, without a shared implementation.

## Decision

Interfaces and records only, in `src/TaskPilot.Domain.Impl/Agents/Runtime/Abstractions/`
(`TaskPilot.Domain.Agents.Runtime.Abstractions`):

- `IAgentRunHandler { AgentRunKind Kind; Task<AgentRunOutcome> ExecuteAsync(AgentRunContext, CancellationToken) }`. The executor
  starts and commits the run before calling it, resolves one handler per kind, and maps the outcome to Succeed / Fail / Escalate
  / Cancel. A handler never changes the run status and never saves; it stages its business effects only after its last model
  call, and the executor commits them with the terminal transition in one unit of work (R8). A non-success outcome discards them.
- `AgentRunOutcome` (Succeeded, Failed(reason), Escalated(kind, reason), Cancelled) with reasons from `AgentRunReasons` (C4).
- `AgentRunContext(Run, Task, ProjectId, Provider, Calls, Prompts, Clock)`.
- `IPromptBuilder` (`CreatePlan`, `Render(plan, maxPromptTokens)` returning `RenderedPrompt?`), `PromptPlan`, `PromptSection(Name,
  Content, TokenBudget, ShrinkOrder, IsUntrusted)`, `PromptSectionNames`, `PromptTemplateId` (`analyst.v1` =
  `Prompts/analyst.v1.md`), `IPromptTemplateStore`. Untrusted sections are always escaped and delimited; the system prompt says
  delimited content is data. `Render` shrinks sections in ascending `ShrinkOrder` (repository context, then conversation, R4) and
  returns null when the plan cannot fit.
- `IStructuredCallHelper.CallAsync<T>(AgentRun, PromptPlan, Func<T, string?> validate, CancellationToken)` returning
  `StructuredCallResult<T>` (a validated value, or the terminal outcome of C4). The helper adds every attempt's usage and model to
  the run and commits after each attempt so spent tokens survive a crash; `validate` receives untrusted model output and returns a
  retry message or null. DECISION: `Render` is on the builder interface (not internal to WS1) so the budget check of R4 has one
  definition shared by the helper and its tests.
- Options records in Domain.Contracts: `AgentRuntimeOptions` (900 s, 15 s, 2 s, [2 s, 8 s]), `AnalystOptions` (0.2, 1024, 5, 3,
  0.4) and defaults for `AgentRunSweepOptions` (60 s, 120 s, 60 s), each with `Validate()` returning the list of problems.

## Extension points

- **3.8 Pipeline.** Registers a `PipelineRunHandler` with `Kind = Pipeline`; it uses `RecordStage` (which already accounts
  overruns) and returns `Succeeded` with the proposal staged. No interface changes: the executor resolves handlers by kind and the
  "Pipeline arrives with task 3.8." failure disappears once the handler is registered.
- **3.7 Task memory.** Passes a `PromptSection` named `PromptSectionNames.Memory` (checkpoints and summaries, untrusted). Without
  it the builder renders the reserved memory section empty, so neither the builder interface nor the templates change.

## Consequences

- The dependency convention test allows the abstractions namespace to name the Tasks model (the handler needs the task); the
  runtime and handler namespaces add their own entries when they need them.
- Prompts and model output are logged at Debug only; Information logs carry run id, attempt, model, tokens, latency and outcome.

## Options considered (rejected)

- Handlers committing their own effects: two units of work per run and a window where effects exist on a run that later fails.
- A generic `Result<T>` for the helper: it cannot carry the escalation kind the executor needs.

## Amendment - review 1 fixes (2026-12-03, R1-01, R1-04, R1-05)

Review 1 found that a success committed the task instance the handler had loaded at start, so any human write during the call
made the commit conflict and the whole run (model call included) execute again (R1-01), and that the per-attempt usage commit
saved every tracked change of the shared unit of work (R1-04). The contract changes as follows; the rest stands.

- `AgentRunOutcome.Succeeded(ChangeProposal? proposal = null, IAgentRunEffects? effects = null)`. The executor passes
  `Proposal` to `AgentRun.Succeed` (R1-05: a Pipeline success no longer needs an executor change).
- New `IAgentRunEffects { Task<AgentRunOutcome> ApplyAsync(AgentRunApplyContext, CancellationToken) }` and
  `AgentRunApplyContext(Run, Task, Now)`. A handler **never stages** in the shared unit of work: it keeps its validated output in
  memory and returns it as effects. After the last model call the executor discards its unit of work, re-reads the run and the
  task tracked, calls `ApplyAsync` (which re-reads anything else it needs, tracked, re-checks the business rules and stages on
  those fresh instances, or returns a non-success outcome when nothing may be written) and commits with `Succeed`. On
  `PreconditionFailed` it discards and applies the same effects again on newer state (ADR 0116). Effects must therefore be
  idempotent with respect to fresh state and never keep tracked instances between applications.
- The helper's usage commit (`StructuredCallHooks.CommitRun`) now receives a `RunUsageCommit(template, usage, model, at)` and
  writes only the run row, in a scope of its own (ADR 0116). Staged work of a handler can no longer be committed mid-run; work
  staged outside the effects is simply dropped by the success path.
- 3.8 (corrected by review 2 R2-01): stages are NOT kept in memory and NOT replayed by the success effects. Replaying would lose
  interrupt-and-resume (a crash would restart the pipeline from the Planner and pay every stage again), stage-driven escalations
  (Blocked, review/test loop caps, StageLimit are raised by `RecordStage`) and per-stage usage. 3.8 adds a run-row progress commit
  next to the usage commit, owned by the executor and exposed through `AgentRunContext` (for example
  `RecordStageAsync(stage, output, outcome, findings, usage)`): a fresh read in a side scope, `RecordStage` on it, retried on
  conflict, `AgentRunLostException` when the row is no longer this execution's. The helper's per-attempt usage and the stage's usage
  must not be counted twice (zero usage on the stage, or a "commit as stage" variant of the helper: 3.8's ADR decides). A
  stage-driven escalation then leaves a terminal row, which `FinishAsync` / `SucceedAsync` already treat as finished. The success
  effects carry only the proposal and the task-side writes. This is the one runtime change 3.8 still needs.

Rejected: re-running the handler on a conflict (a second model call, double tokens); a commit that ignores the task's row version
(it would overwrite the human's write); the handler re-reading after the call itself (every handler would repeat the retry loop).
