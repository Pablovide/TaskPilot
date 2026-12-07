# Flow: reassignment

Operation: `AssignTask` (`PUT /tasks/{taskId}/assignee`). Rules: T-12..T-16; R6, R7; ADR 0029, 0040, 0137.

## Human to agent (202)

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant H as QueueRunOnReassignedToAgent
    participant SQL as SQL Server
    participant RabbitMQ
    participant Worker
    participant LLM
    Web->>Api: AssignTask {assignee: Agent, workingBranch, instruction} If-Match "5"
    Api->>SQL: load TaskItem (Version 5, assignee = human)
    Api->>Domain: TaskItem.Reassign(to, by, contextNote, instruction, branch, now)
    Domain-->>Api: Success, raises TaskReassigned, records Reassignment
    Api->>H: dispatch TaskReassigned (in process, same unit of work)
    H->>Domain: AgentRun.Queue(taskItemId, Pipeline, tokenBudget, limits, now)
    Domain-->>H: AgentRun (Queued)
    Api->>SQL: SaveChanges (one unit of work: task, Reassignment, run, ActivityEntry)
    Api->>RabbitMQ: publish RunAgentRun (after commit hook of task 2.7)
    Api-->>Web: 202 + Location /api/v1/agent-runs/{runId} + AgentRun
    Worker->>RabbitMQ: consume run message
    Worker->>LLM: execute pipeline
    Web->>Api: GET /agent-runs/{runId} (poll, agents module)
```

The 202 carrying the run id depends on the after-commit hook of task 2.7 (`AgentRunQueued` event). Until it exists the run is
published by the Queued-run sweep, so the worker may start it only at the next sweep (ADR 0040, ADR 0042).

Known gaps (task-status.md): G7, a hand-over of a task outside ToDo still queues a run whose `StartDoing` is then refused, so the
run fails and the board does not change; G4, a first assignment never queues a run. Retry after a Failed, Cancelled or Escalated
run is the two-step hand-over (assign to a human, then back to the agent), because assigning the agent again is 409
`Tasks.SameAssignee`; a retry command is a requested domain change.

Missing instruction: `Reassign` returns `Tasks.InstructionRequired`; the API answers 400 with `errors.instruction`.

## Other directions (200)

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as SQL Server
    Web->>Api: AssignTask {assignee: Human, workingBranch?} If-Match "6"
    Api->>Domain: TaskItem.Reassign(to, by, contextNote, null, branch, now)
    Domain-->>Api: Success, raises TaskReassigned
    Api->>SQL: SaveChanges, dispatch TaskReassigned -> ActivityEntry
    Api-->>Web: 200 Task + ETag "7"
```

Agent to human and human to human follow this path; no run is queued. A task with no assignee uses `TaskItem.Assign` (no `Reassignment`, no event, always 200, even for the agent).
Errors: 409 `Tasks.SameAssignee`, 409 `Tasks.TaskClosed`, 400 `Tasks.WorkingBranchRequired` (a context note is optional and deprecated, ADR 0137), 412 stale `If-Match`.
