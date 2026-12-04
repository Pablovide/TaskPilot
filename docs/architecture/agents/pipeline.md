# Pipeline agent (tasks 3.7 + 3.8)

Skeleton written by 3.7/3.8 WS0 with the contract facts (`docs/orchestration/agent-pipeline/contract.md`, P1-P12, C1-C30); WS2
completes it with the prompts, one prompt example per stage and the handler details. ADRs: 0123 (profile, MissingContext),
0124 (stage records, edits, proposal), 0125 (task memory), 0126 (ports). The analyst (`analyst.md`) is the pattern it copies.

## Purpose

A member hands a ready task (ToDo or Doing) to the AI Agent with an instruction, a working branch and a context note
(`AssignTask`, ADR 0040). The Worker runs a bounded three-stage pipeline over the task, its memory and a bounded repository
context and produces a reviewable change proposal: the plan, structured edits validated against the clone, and a unified diff to
download. The task moves ToDo -> Doing -> Review on its own. Nothing is ever written to Git (ADR 0009): the proposal is applied
by a human (`git apply`).

## Profile

`PipelineProfile` on `RunLimits.Profile`, copied into the run at queue time from `Agents__Pipeline__Profile` (C3, C18).

| Profile | Sequence | Reviewer bounce | Status |
|---|---|---|---|
| Minimal (0, default) | Planner -> Implementer -> Reviewer; Reviewer Pass -> `NextStage` null | always back to the Implementer (findings stored) | built in 3.8 |
| Full (1) | Planner -> Architect -> Implementer -> Reviewer -> Tester | Design / Pattern -> Architect, else Implementer | domain only; `PipelineOptions.Validate()` rejects it until task 9b |

Recording Architect or Tester on a Minimal run answers `Agents.WrongStage`. Loop rule (C2): a bounce while `ReviewCycles <
MaxReviewCycles` (3) increments the counter and goes back to the Implementer; the fourth bounce escalates `ReviewLoopLimit` with
`ReviewCycles == 3` after 9 stage executions (P, I, R x4 with I between). Global cap `MaxStageExecutions` (20) unchanged.

## Stages

| Stage | Template | Output record (catalogue name, golden file) | Wire schema name | Outcomes |
|---|---|---|---|---|
| Planner | `planner.v1` | `PlannerOutput` (`planner-output`) | `PlannerOutput` | Pass, Blocked, MissingContext |
| Implementer | `implementer.v1` | `ImplementerOutput` (`implementer-output`) | `ImplementerOutput` | Pass, Blocked, MissingContext |
| Reviewer | `reviewer.v1` | `ReviewerOutput` (`reviewer-output`) | `ReviewerOutput` | Pass, Bounce, Blocked |

Golden schemas: `docs/architecture/ai-schemas/<catalogue name>.schema.json`. The adapter passes the record's type name as the JSON
schema name; Ollama's `/api/chat` receives only the schema body in `format`, so a stub tells the stages apart by its properties
(`steps` = planner, `edits` = implementer, `comments` = reviewer). Every property is required; nullable ones (`missingContext`,
`search`, `replace`, `content`, a comment's `path`) must be sent as `null`. The outcome enum the model sees is `pass | bounce |
blocked`: a stage asks for context through its `missingContext` text, which the handler records as outcome MissingContext.

## Inputs per stage

All sections except the trusted limits are untrusted data, delimited and escaped (`IsUntrusted: true`); prompts and outputs are
logged at Debug only.

- Planner: task (title, description), instruction, conversation, `memory` (C17), repository context (query = title + description
  + instruction).
- Implementer: plan and steps, the FULL current content of `FilesToChange` at the base commit (`IRepositoryFileReader`, 64 KiB per
  file), `memory`, review feedback (the last Reviewer comments) on loops, repository context with `pathHints` = FilesToRead +
  FilesToChange.
- Reviewer: plan, the rendered unified diff, the changed files' new content around the edits, `memory`.

Call budget (C22): `remaining * weight / sum(weights of the stages still expected)`, weights planner 30, implementer 50, reviewer
20; shrink order repository, conversation, memory, then `Escalate(TokenBudget)`.

## Outputs per stage

- `PlannerOutput(Plan 1-6000, Steps 1-12, FilesToRead 0-20, FilesToChange 1-20, MissingContext null | 10-500)`.
- `ImplementerOutput(Edits 1-30 of ProposedEdit(Path, Kind, Search?, Replace?, Content?), Notes 0-2000, MissingContext)`.
- `ReviewerOutput(Outcome, Findings, Rationale 1-3000, Comments 0-20 of ReviewComment(Path?, Note))`.

With MissingContext set, Steps / FilesToChange / Edits may be empty. Bounds are checked by the handler (WS2), not the records. The
validated output is stored on the stage as camelCase JSON (`StageExecution.Output`) with its template id.

## Edit rules

Validated against the clone at the run's base commit (`EditSet`, pure, WS2): Modify needs `Search` exactly once in the current
content and `Replace` (may be empty); Create needs a missing path and `Content`; Delete needs an existing path. No path outside the
repository, no `..`, no `.git/`, nothing the exclusion list covers (`RepositoryFileState.Status` Excluded / TooLarge / Binary /
Invalid), total edited content <= 200 KiB (`Agents__Pipeline__MaxEditBytes`). A violation is an invalid output for the
structured-call retry (which edit, which rule). The diff: 3 lines of context, `a/` `b/` prefixes, `git apply` compatible.

## Limits

`MaxReviewCycles` 3, `MaxStageExecutions` 20, `MaxAttempts` 3, token budget from `AiProviderConfig.MaxTokensPerRun`; options
(C18): temperature 0.2, output tokens planner 1500 / implementer 4096 / reviewer 1024, `MaxFileBytes` 65536, `MaxEditBytes`
204800, `RepositoryContextShare` 0.4; memory share 0.15 (`Agents__Memory__Share`).

## Failure table

| Situation | Run | Reason | Task (P5) |
|---|---|---|---|
| Start check: project archived / task not ToDo or Doing / blocked / not assigned to the agent / no synced clone | Failed, nothing recorded | `ProjectArchived` / `TaskNotWorkable` / `TaskBlocked` / `TaskNotAssignedToAgent` / `RepositoryNotSynced` | unchanged |
| Planner or Implementer MissingContext | Escalated MissingContext | `The agent needs more context from a human.` | back to Backlog, reassigned to the delegating human |
| Stage Blocked, or invalid output after 3 attempts | Escalated Blocked | `The {stage} stage was blocked.` / `InvalidOutput` | flagged blocked, assignee kept |
| Fourth reviewer bounce | Escalated ReviewLoopLimit | `The reviewer bounced more than 3 times.` | flagged blocked |
| Stage cap | Escalated StageLimit | `The pipeline used all 20 allowed stage executions.` | flagged blocked |
| Budget does not fit after shrinking | Escalated TokenBudget | `TokenBudgetExceeded` | flagged blocked |
| Provider down after retries, timeout, cancelled | Failed / Cancelled | 3.6 reasons | unchanged; summary written |
| Reviewer Pass | Succeeded with the proposal | - | Doing -> Review |

Every terminal Pipeline run adds one `TaskSummary` (P4, C15).

## Resume

Each stage and the base are committed in a side scope as they happen (`IAgentRunStageRecorder`, C7). On `Attempt > 1` the handler
continues at `NextStage` from the recorded outputs (C8): the plan is the last Planner output; before the Reviewer the last edits
are re-validated and re-rendered against the run's `BaseCommit`; before the Implementer after a bounce the last Reviewer comments
are the feedback. Nothing recorded runs again.
