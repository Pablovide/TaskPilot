# ADR 0123 - Pipeline profile and the MissingContext stage outcome

- Status: Accepted (amended by [0162](0162-full-pipeline-profile-by-configuration.md): `Validate()` accepts Full, the startup refusal is gone)
- Date: 2026-12-04
- Implements: P2, C2-C5 of tasks 3.7 + 3.8 (`docs/orchestration/agent-pipeline/contract.md`)
- Relates to: [0010](0010-typed-escalation.md), [0113](0113-agent-run-lifecycle-additions.md)

## Context

The domain pipeline of task 2.x walks five stages (Planner, Architect, Implementer, Reviewer, Tester). Task 3.8 builds only
three; architect and tester arrive with 9b. A stage also needs a way to hand the task back to a human when it cannot proceed
without more context, and the 3.6 runtime already adds every call's usage to the run.

## Decision

- `enum PipelineProfile { Minimal = 0, Full = 1 }` on `RunLimits.Profile` (default Minimal; column `Limits_Profile`). Minimal:
  Planner -> Implementer -> Reviewer -> done; a reviewer bounce always returns to the Implementer (findings still stored); Architect
  and Tester are never `NextStage` (`Agents.WrongStage`). Full keeps the five-stage rules unchanged; its tests pass Full explicitly.
- Loop rule unchanged and shared (C2): the bounce that would exceed `MaxReviewCycles` escalates `ReviewLoopLimit`; with 3 that is
  the fourth bounce after 9 executions, `ReviewCycles == 3`.
- `StageOutcome.MissingContext = 3`, valid for Planner and Implementer only (`Agents.StageCannotAskForContext` otherwise). The
  stage is stored and the run escalates `MissingContext` with the fixed reason `The agent needs more context from a human.`; the
  model's question stays in the stage output (data).
- `RecordStage(..., promptTemplate = null, countUsage = true)`: the runtime passes `countUsage: false` because the call helper
  already added every attempt's usage; the stage keeps its usage for reporting and neither the total nor the budget check changes.
- `PipelineOptions.Validate()` rejects Full at Api and Worker startup with "Agents:Pipeline:Profile Full needs the architect and
  tester stages (task 9b); use Minimal."

## Consequences

- Runs stored before 3.8 read as Minimal (column default 0); no Pipeline run existed before 3.8 (the 3.6 placeholder failed them).
- The model never sees `missingContext` as an outcome value (schema transform, ADR 0124); the reviewer cannot ask for context.
- Alternative rejected: a separate run kind for the minimal pipeline (duplicates the state machine and every query).
