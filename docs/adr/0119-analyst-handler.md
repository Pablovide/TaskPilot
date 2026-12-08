# ADR 0119 - Analyst run handler: inputs, validation and effects

- Status: Accepted (amended by 0139: a task that left Backlog cancels the run and nothing is stored)
- Date: 2026-12-03
- Implements: R7, R8, C4, C7, C10, C16, C17 of task 3.6 (`docs/orchestration/analyst-agent/contract.md`)
- Relates to: [0043](0043-refinement-answers-as-comments.md), [0044](0044-run-cancellation-and-single-active-run.md),
  [0089](0089-activity-entries-written-by-in-process-handlers.md), [0115](0115-agent-runtime-abstractions.md)

## Context

The runtime (WS1) runs any `AgentRun` through an `IAgentRunHandler` (ADR 0115). The analyst is the first handler: it must read the
task, comments, rounds and repository context, make one structured call, and turn a validated answer into rounds, agent comments
and an automatic Backlog -> ToDo promotion, without ever persisting something the executor has not decided to commit.

## Decision

- `AnalystRunHandler` (`TaskPilot.Domain.Agents.Analyst`) checks the task (Backlog, not blocked: C4 Failed, nothing posted) and,
  without calling the model, fails with the generic C4 text when an Open round is unanswered or no round is left (races the queue
  pre-checks exclude). It builds five sections (`task`, `conversation`, `previous-rounds`, `repository-context` untrusted; a trusted
  `limits` section with the round number and the configurable question limit), records `analyst.v1` on the run and calls
  `CallAsync<AnalystOutput>` once with `AnalystOptions` temperature and output tokens.
- Budgets: call budget = run budget - used - output tokens (at least 1); repository = `RepositoryContextShare` of it; shrink order
  repository (1), then conversation (2).
- Repository context only from a successfully synced link on its default branch. `RepositoryNotSynced`, no link or never synced:
  `No repository linked`. Any other failed `Result`: the same text plus `IAgentRunLog.Warning("Analyst.RepositoryContextUnavailable",
  runId, code)` (the lead's logging port; Domain.Impl has no logging dependency). Exceptions propagate (R2 policy).
- `AnalystOutputValidator` returns the first violation as a fixed short message with no model text; duplicates use a key that is
  trimmed, whitespace-collapsed and lower-cased (invariant).
- Effects (`AnalystEffects`) are staged only after the call returned and a final cancellation check, on the tracked task and
  rounds: Evaluate / Create (C7, with rationale and run id), agent comments with the C17 copy (each question comment created before
  its round so its id is linked), `PromoteToToDo(ready, Actor.Agent(), now)`. The handler never saves and returns `Succeeded`; the
  executor commits with `Succeed` in one unit of work.
- Promotion failure: the round stays Ready, the run succeeds, and a second `RefinementEvaluated` activity entry carries
  `"promotion":"Failed","error":"<domain error code>"`. No ActivityType is added.
- `RefinementEvaluatedActivityHandler` writes `{v, roundNumber, outcome, proposedScore, confirmedScore?, questions}` from
  `RefinementRoundEvaluated` (C16).
- The handler reads `now` from `AgentRunContext.Clock` (C8); the clock-read convention test allows `TimeProvider.GetUtcNow` in the
  handler only.

## Consequences

- A cancelled, failed or escalated run leaves no comment, round or promotion; usage committed by the helper stays.
- Two RefinementEvaluated entries can appear for one evaluation when the promotion fails; the UI shows the second as "promotion
  failed" (WS4).
- The prompt is pinned by a golden file (`docs/architecture/agents/analyst.prompt-example.md`); any template or section change shows
  in review. The golden uses a local builder double until WS1's builder is integrated, then the lead may regenerate it with the real
  builder.
- The Worker must register `AddAnalystAgent(boundOptions)` (it needs `IAgentRunLog`); the template needs the
  `EmbeddedResource` line in `TaskPilot.Domain.Impl.csproj`.

## Alternatives rejected

- A `StatusChanged` entry for a failed promotion (it would read as a status change that did not happen); a new ActivityType.
- Calling the model and failing at `Evaluate` / `Create` when the round state is wrong (tokens spent for nothing).
- Catching every provider exception as "no repository" (would hide programming errors and infrastructure faults).
- Templating the question limit into the system text (the template is fixed, versioned text; the golden would vary with config).

## Amendment - review 1 fixes (2026-12-03, R1-01, R1-02, R1-03, R1-15)

- The handler no longer stages anything. After the call and the final cancellation check it returns
  `Succeeded(effects: AnalystEffects(output))`. `AnalystEffects.ApplyAsync` runs on the executor's fresh reads (ADR 0115/0116):
  it reads the project and the task's open round (tracked) and the round count again, then stages Evaluate / Create, the C17
  comments and the promotion on the fresh task.
- **Archived project (R1-03, R9).** New C4 reason `AgentRunReasons.ProjectArchived` = "The project is archived.": checked at
  start (no model call) and again by the effects (nothing written). Rejected: `ArchiveProject` cancelling active runs (a
  cross-module write from the projects service for a rule the run can check itself).
- **Task changed during the call (R1-02).** Blocked or no longer in Backlog on the fresh read: the round is still stored (Ready,
  or the next round with its questions) and a Ready verdict takes the R8 promotion-failure branch; the run succeeds.
- **One timeline entry (R1-15).** Replaces "a second `RefinementEvaluated` activity entry": on a failed promotion
  `RefinementRound.RecordPromotionFailure(code)` amends the round's pending `RefinementRoundEvaluated` (new optional
  `PromotionError`), so its one entry carries `"promotion":"Failed","error":"<code>"`. `AggregateRoot.ReplacePendingEvent` is
  the mechanism (an event is amended only before dispatch). The handler no longer needs `IActivityEntryRepository`.
