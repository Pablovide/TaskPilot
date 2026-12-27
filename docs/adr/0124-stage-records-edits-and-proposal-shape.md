# ADR 0124 - Stage records, structured edits and the proposal shape

- Status: Accepted (amended by [0162](0162-full-pipeline-profile-by-configuration.md): the API proposal gains `designNotes`; a Full test summary starts with a fixed static-validation line)
- Date: 2026-12-04
- Implements: P6, P7, C6, C9, C10, C21 of tasks 3.7 + 3.8
- Relates to: [0009](0009-read-only-git-repository-access.md), [0045](0045-typed-read-only-agent-outputs.md), [0095](0095-structured-output-schemas.md)

## Context

The 3.5a stage records were single fields (`Plan`, `Patch`). A free-text patch from a small local model cannot be trusted to
apply; TaskPilot must validate edits against the clone and render the diff itself, and the run must keep enough to resume and to
show progress.

## Decision

- Records in `Domain.Contracts/Agents/Llm`: `PlannerOutput(Plan, Steps, FilesToRead, FilesToChange, MissingContext?)`,
  `ImplementerOutput(Edits, Notes, MissingContext?)` with `ProposedEdit(Path, EditKind Kind, Search?, Replace?, Content?)` and
  `EditKind { Modify, Create, Delete }`, `ReviewerOutput(Outcome, Findings, Rationale, Comments)` with `ReviewComment(Path?, Note)`.
  Bounds are the handler's job. Catalogue names (golden files): `planner-output`, `implementer-output`, `reviewer-output`
  (existing naming kept; the wire name is the type name).
- Schema transform: every property is required, nullable ones through a `"null"` type union (the strict structured-output
  convention; matches `LlmJson`'s required constructor parameters); the `StageOutcome` enum the model sees omits
  `missingContext`.
- `StageExecution` gains `PromptTemplate` (<= 100); `Output` holds the validated record as camelCase JSON. `RecordStage` raises
  `AgentStageRecorded(RunId, TaskItemId, Stage, Cycle, Outcome, Findings, Usage, PromptTemplate, Model, OccurredAt)` before any
  status change the outcome causes.
- `AgentRun.BaseCommit` (40 lowercase hex) and `Branch` (`BranchName?`), set once by `RecordBase` while Running (same values
  idempotent, `Agents.BaseAlreadyRecorded` otherwise).
- `ChangeProposal.Create(plan, designNotes, patch, testSummary, editsJson, baseCommit, branch, now)`: plan, patch, edits JSON, a
  40-hex base and a branch are required (`Agents.ProposalInvalid`); `TestsNotExecuted` is the Minimal test summary. The API shape
  is `{runId, plan, steps, files[{path, kind, added, removed}], diff, baseCommit, branch, testSummary, createdAt}` and the patch
  downloads as `TP-<n>-run-<8 hex>.diff`.

## Consequences

- The golden schemas of the three records changed; the stub and the live tests follow them.
- Old free-patch records are gone; Architect and Tester records stay for 9b.
- Alternative rejected: storing the diff only (the edits are needed to re-validate on resume and to list files).
