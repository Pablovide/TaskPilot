# ADR 0125 - Task memory domain: run summaries and the summary event

- Status: Accepted
- Date: 2026-12-04
- Implements: P4, P9, C14, C15 of tasks 3.7 + 3.8
- Relates to: [0089](0089-activity-entries-written-by-in-process-handlers.md)

## Context

A task handed back and forth between humans and the agent needs a memory the next run reads: what each run did, how it ended,
what humans noted. `TaskSummary` existed without a link to the run and without an event.

## Decision

- `TaskSummary.RunId` (`AgentRunId?`, no foreign key: Tasks never references the Agents tables; indexed for idempotency).
- `TaskItem.AddSummary(author, body, outcome, now, AgentRunId? runId = null)`: body trimmed, 1-4000 characters
  (`Tasks.SummaryBodyRequired`, `Tasks.SummaryBodyTooLong`), raises `TaskSummaryAdded(TaskItemId, SummaryId, Outcome, Author,
  RunId?, OccurredAt)`.
- One summary per terminal Pipeline run, written by the in-process handler `AddRunSummaryOnPipelineRunFinished` (WS1) in the same
  `SaveChanges` as the terminal transition; outcome Completed / Partial / Failed by the C15 table; deterministic body, no LLM call.
- `ActivityType` appends `AgentStageCompleted = 16`, `AgentHandover = 17`, `SummaryAdded = 18` with the C14 data shapes; a human ->
  agent hand-over writes one `AgentHandover` entry instead of `Reassigned`.
- New errors: `Tasks.SummaryOutcomeRequired` (400), `Tasks.AgentHandoverNotAllowed` (409), `Tasks.AgentRunActive` (409).

## Consequences

- `TaskSummaries.Body` becomes `nvarchar(4000)` (no human summaries could exist before: the endpoint was 501).
- The memory provider (C17) reads summaries and reassignments from the task aggregate; nothing else stores memory.
- Alternative rejected: a separate memory aggregate (a second write per terminal transition across modules).
