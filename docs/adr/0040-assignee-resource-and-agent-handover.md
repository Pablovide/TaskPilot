# ADR 0040 - Assignee as a resource; human to agent hand-over returns 202

- Status: Accepted
- Date: 2026-10-22

## Context

Assignment maps to two domain commands: `Assign` (first assignee, no event) and `Reassign` (hand-over with context note, branch and, for human to agent, an instruction; raises `TaskReassigned`). Handing a task to the agent starts long work that must not hold the HTTP request (ADR 0003, 0029).

## Decision

`PUT /tasks/{taskId}/assignee` sets the assignee; the API picks `Assign` or `Reassign` from the task state. Human to agent returns `202 Accepted` with `Location: /api/v1/agent-runs/{runId}` and a minimal run reference; the reassignment and `AgentRun.Queue` commit in one unit of work and the message is published after commit. Human to human and agent to human return 200 with the task. A first assignment is always 200 and queues no run. A missing instruction is 400 with `errors.instruction` (no 422).

## Options considered

- Separate `assign` and `reassign` endpoints: rejected, the client does not need to know which command applies.
- Queue a run on first assignment to the agent: rejected, `Assign` raises no event, so the work would start without a recorded hand-over.

## Consequences

The request carries a `contextNote` (the domain requires it) beyond R6's listed fields. Clients poll the run through the agents module.
