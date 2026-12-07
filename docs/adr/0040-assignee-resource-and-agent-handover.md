# ADR 0040 - Assignee as a resource; human to agent hand-over returns 202

- Status: Accepted (context-note rule superseded by 0137; retry after a terminal run is `RetryAgentRun`, ADR 0141, not the two-step hand-over)
- Date: 2026-10-22

## Context

Assignment maps to two domain commands: `Assign` (first assignee, no event) and `Reassign` (hand-over with context note, branch and, for human to agent, an instruction; raises `TaskReassigned`). Handing a task to the agent starts long work that must not hold the HTTP request (ADR 0003, 0029).

## Decision

`PUT /tasks/{taskId}/assignee` sets the assignee; the API picks `Assign` or `Reassign` from the task state. Human to agent returns `202 Accepted` with `Location: /api/v1/agent-runs/{runId}` and the full `AgentRun` resource. The run is queued by the in-process handler `QueueRunOnReassignedToAgent` in the same unit of work as the reassignment, and the message is published after commit. Human to human and agent to human return 200 with the task. A first assignment is always 200 and queues no run. A missing instruction is 400 with `errors.instruction` (no 422).

## Options considered

- Separate `assign` and `reassign` endpoints: rejected, the client does not need to know which command applies.
- Queue a run on first assignment to the agent: rejected, `Assign` raises no event, so the work would start without a recorded hand-over.

## Consequences

The 202 that carries the run id depends on the after-commit hook of task 2.7 (`AgentRunQueued` event); until it exists the run is published by the Queued-run sweep and may start only at the next sweep. A hand-over of a task outside ToDo queues a run that fails at `StartDoing` (gap G7), and a first assignment never runs (gap G4). Retrying a Failed, Cancelled or Escalated pipeline run is the supported two-step hand-over (assign to a human, then back to the agent), because assigning the agent again is 409 `Tasks.SameAssignee`; a retry command, or allowing `SameAssignee` when the last run is terminal, is a requested domain change and no endpoint is added.


The request carries a `contextNote` (the domain requires it) beyond R6's listed fields. Clients poll the run through the agents module.
