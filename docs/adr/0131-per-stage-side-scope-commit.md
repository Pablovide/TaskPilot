# ADR 0131 - Per-stage side-scope commit (RecordStageAsync)

- Status: Accepted
- Date: 2026-12-04
- Implements: P7 (runtime addition R2-01 of 3.6), C5, C7, C10 of tasks 3.7 + 3.8
- Relates to: [0115](0115-agent-runtime-abstractions.md), [0116](0116-agent-run-executor-delivery-and-recovery.md),
  [0118](0118-structured-call-helper.md), [0126](0126-ports-for-the-pipeline-and-the-hand-over.md),
  [0129](0129-pipeline-handler-stage-flow-and-resume.md)

## Context

The 3.6 executor applies a handler's business writes once, after the last model call, and discards its unit of work on every
other outcome. Pipeline stages cannot wait for that: a crash would lose them, stage-driven escalations would never be written,
and the UI would see no progress. 3.6 already commits each attempt's usage on the run row in a side scope (`AgentRunSession`).

## Decision

- `AgentRunSession` implements `IAgentRunStageRecorder`; the executor passes the session itself as `AgentRunContext.Stages` (the
  one executor change: it replaces WS0's throwing `NotSupportedStageRecorder`).
- `RecordAsync(StageRecord)` and `RecordBaseAsync(commit, branch)` each, behind the session's gate (shared with the usage commit
  and the heartbeat, so writes never race on the row version): open a new scope, read the run fresh, apply the lost-run rule
  (missing, not Running or another attempt -> `AgentRunLostException`, which the executor maps to Ignored), apply
  `AgentRun.RecordStage(..., now, template, countUsage: false)` or `AgentRun.RecordBase(...)`, save the row only, and answer
  `StageRecordResult(Recorded, Status, NextStage, ReviewCycles, Escalation)` from the fresh row. A domain refusal answers
  `Recorded = false` without saving. A `PreconditionFailed` (a heartbeat of another process, a cancellation request) re-reads in a
  new scope and applies again, up to 3 times, so no domain event is dispatched twice; any other save error throws.
- `countUsage: false` (C5): the helper already added and committed every attempt's usage; the stage stores its usage for
  reporting only, so the run total is counted once.
- The side scope's `SaveChanges` dispatches the domain events of the stage in-process (`AgentStageRecorded`, and
  `AgentRunStatusChanged` when the stage escalates), so the 3.7 activity and choreography handlers run with the stage commit.
- An escalation caused by a stage is terminal when the recorder returns; the handler returns the matching `Escalated` outcome and
  the executor's finish step, reading the row terminal, only reports `Finished`.

## Consequences

- Recorded stages, cycles, escalations and the base survive whatever the executor later discards (tested by recording a stage
  and failing the run: the stage stays).
- The executor's unit of work is never saved mid-run; the handler's in-memory run keeps only the usage the helper adds.
- Alternative rejected: saving the stage through the executor's unit of work (would bypass the gate and the lost-run rule and
  could commit whatever else is tracked there).
