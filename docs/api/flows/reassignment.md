# Flow: reassignment

Operation: `AssignTask` (`PUT /tasks/{taskId}/assignee`). Rules: T-12..T-16; R6, R7; ADR 0029, 0040.

## Human to agent (202)

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as SQL Server
    participant RabbitMQ
    participant Worker
    participant LLM
    Web->>Api: AssignTask {assignee: Agent, workingBranch, contextNote, instruction} If-Match "5"
    Api->>SQL: load TaskItem (Version 5, assignee = human)
    Api->>Domain: TaskItem.Reassign(to, by, contextNote, instruction, branch, now)
    Domain-->>Api: Success, raises TaskReassigned, records Reassignment
    Api->>Domain: AgentRun.Queue(kind, taskId, tokenBudget)
    Domain-->>Api: AgentRun (Queued)
    Api->>SQL: SaveChanges (one unit of work), dispatch TaskReassigned -> ActivityEntry
    Api->>RabbitMQ: publish run message (after commit)
    Api-->>Web: 202 + Location /api/v1/agent-runs/{runId} + QueuedAgentRun
    Worker->>RabbitMQ: consume run message
    Worker->>LLM: execute pipeline
    Web->>Api: GET /agent-runs/{runId} (poll, agents module)
```

Missing instruction: `Reassign` returns `Tasks.InstructionRequired`; the API answers 400 with `errors.instruction`.

## Other directions (200)

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as SQL Server
    Web->>Api: AssignTask {assignee: Human, contextNote, workingBranch?} If-Match "6"
    Api->>Domain: TaskItem.Reassign(to, by, contextNote, null, branch, now)
    Domain-->>Api: Success, raises TaskReassigned
    Api->>SQL: SaveChanges, dispatch TaskReassigned -> ActivityEntry
    Api-->>Web: 200 Task + ETag "7"
```

Agent to human and human to human follow this path; no run is queued. A task with no assignee uses `TaskItem.Assign` (no `Reassignment`, no event, always 200, even for the agent).
Errors: 409 `Tasks.SameAssignee`, 409 `Tasks.TaskClosed`, 400 `Tasks.ContextNoteRequired` / `Tasks.WorkingBranchRequired`, 412 stale `If-Match`.
