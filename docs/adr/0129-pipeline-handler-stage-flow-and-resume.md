# ADR 0129 - Pipeline handler: stage flow, budgets and resume

- Status: Accepted (amended by [0163](0163-architect-tester-routing-and-static-validation.md): Full stages, feedback and resume derived from the recorded stages;
  and by [0164](0164-agents-deliver-to-git.md): after the run, a delivery can push the proposal)
- Date: 2026-12-04
- Implements: P6, P7, P9, C2, C8, C22, C23 of tasks 3.7 + 3.8
- Relates to: [0009](0009-read-only-git-repository-access.md), [0115](0115-agent-runtime-abstractions.md),
  [0118](0118-structured-call-helper.md), [0119](0119-analyst-handler.md), [0123](0123-pipeline-profile-and-missing-context-outcome.md),
  [0126](0126-ports-for-the-pipeline-and-the-hand-over.md), [0130](0130-edit-model-validation-and-diff.md),
  [0131](0131-per-stage-side-scope-commit.md)

## Context

The 3.6 runtime runs one handler per run kind; the analyst makes one structured call and returns effects. The Minimal pipeline
makes three to nine calls per run, each stage depending on the previous one, must survive a Worker crash between stages, and must
produce a reviewable proposal without ever writing to Git.

## Decision

- `PipelineRunHandler` (`Domain.Impl/Agents/Pipeline`, `Kind = Pipeline`, scoped, registered by `AddPipelineAgent`) depends on
  ports only: `IProjectRepository`, `IRepositoryContextProvider`, `IRepositoryFileReader`, `ITaskMemoryProvider`,
  `PipelineOptions`, `AgentRuntimeOptions` (memory share) and `IAgentRunLog`.
- Start checks (C23), in order, before any call and recording nothing: project archived (`ProjectArchived`), task not ToDo or
  Doing (`TaskNotWorkable`), blocked (`TaskBlocked`), assignee not the agent (`TaskNotAssignedToAgent`), base not resolvable
  (`RepositoryNotSynced`). Then the base is resolved (`ResolveBaseAsync` with the task's working branch: its head when the clone
  has it, else the default branch head) and recorded through the stage recorder before the planner call. A resumed run keeps its
  recorded base and does not resolve it again, so every attempt validates against the same commit.
- Stage loop on the recorder's answer (not on the in-memory run, whose stages are the executor's read at start): Planner ->
  Implementer -> Reviewer; Reviewer Bounce -> Implementer with the reviewer's rationale and comments as `review-feedback`; Reviewer
  Pass -> `NextStage` null -> `Succeeded(ChangeProposal.Create(plan, "", diff, TestsNotExecuted, editsJson, base, branch, now))`
  with no effects (the task moves are choreography, P5). The loop limit, the stage cap and the escalations are the domain's (C2).
- Each stage: sections (all untrusted, delimited and escaped) -> `CreatePlan(<stage>.v1, schema, MaxOutputTokens, Temperature)`
  -> `IStructuredCallHelper.CallAsync` with the P6 bounds (`PipelineOutputValidator`) and, for the implementer, the `EditSet`
  rules in the `validate` callback -> `RecordStageAsync`. Planner and Implementer record `MissingContext` when their question is
  set (the run escalates with the fixed reason); the Reviewer records its outcome, with findings only on a bounce. A helper
  terminal outcome (three invalid answers, budget, provider) is returned unchanged and records no stage.
- Sections: planner = task, instruction (latest hand-over to the agent), conversation, memory, repository context (query = title
  + description + instruction); implementer = task, instruction, plan and steps, the full content of `FilesToChange` at the base
  commit (never cut by a section budget), review feedback on loops, memory, repository context (path hints = files to read +
  files to change); reviewer = task, instruction, plan, the unified diff (never cut), implementer notes, the changed files' new
  content (20 lines around each change), memory, repository context. Shrink order: repository context, conversation (or the
  changed-content excerpt), memory.
- Budgets (C22): call budget = `remaining * weight / sum(weights still expected in this loop)` with planner 30, implementer 50,
  reviewer 20; the prompt part is `call budget - MaxOutputTokens` (at least 1); the repository context gets
  `RepositoryContextShare` (0.4) of it and memory `MemoryShare` (0.15); the helper's guard (3.6) still decides with the real
  remainder and escalates `TokenBudget`.
- Resume (C8): on any attempt the handler continues at the run's `NextStage` from the recorded outputs: the plan is the last
  Planner output; before a Reviewer (or a proposal after a recorded Pass) the last Implementer edits are re-read, re-validated
  and re-rendered against the recorded base; before an Implementer after a bounce the last Reviewer output is the feedback.
  Nothing recorded runs again. Edits that no longer validate fail the run with the generic reason.
- Cancellation and heartbeat as 3.6: the token propagates into every call, and the handler checks it between stages.
- Observability (P9): one Information line per stage (`Pipeline.StageCompleted`: run id, attempt, stage, cycle, model, tokens,
  latency, outcome class) and one when a stage call ends the run (`Pipeline.StageEnded`); prompts, outputs and the rendered diff
  only through `IAgentRunLog.Detail` (Debug, Development).

## Consequences

- A crash costs at most the stage that was running; the UI sees each stage as soon as it is recorded.
- The handler never writes the shared unit of work and never calls Git; a person applies the proposal, or a delivery pushes it after the run (ADR 0164).
- Alternatives rejected: replaying stages from success effects (a crash would lose them), re-resolving the base on resume (could
  move the base under recorded edits), letting the model choose files outside the plan's files to change (the edits could not be
  validated against content read before the call).
