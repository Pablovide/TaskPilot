# Flow: board move

Operations: `GetBoard`, `MoveTask`, `PromoteTask`, `UpdateTask` (tasks module). Rules: T-04..T-11, T-30, T-34; ADR 0017, 0038, 0039, 0069, 0135, 0158, 0160.

## Dragging a card between columns

Every board card carries `version`; the ETag of the task is `"<version>"`, so the client sends `If-Match: "<version>"` straight from the card, without a `GetTask` first. `TaskTransitions.ForDrag` picks the command; the aggregate still enforces its own guards.

Order inside the unit of work: `TaskItem.Move(position)` runs BEFORE the status command (a task in Done refuses `Move` with `Tasks.TaskClosed`). When `to` is `Done`, `position` is ignored.

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as PostgreSQL
    Web->>Api: GetBoard (projectId)
    Api->>SQL: read five columns, cards by position
    Api-->>Web: 200 Board (cards with version, e.g. 7)
    Web->>Api: MoveTask {to: Review, position} If-Match "7"
    Api->>SQL: load TaskItem (Version 7)
    Api->>Domain: TaskTransitions.ForDrag(Doing, Review)
    Domain-->>Api: BoardDragCommand.SendToReview
    Api->>Domain: TaskItem.Move(position)
    Api->>Domain: TaskItem.SendToReview(by, now)
    Domain-->>Api: Success, raises TaskStatusChanged
    Api->>SQL: SaveChanges (Version check), dispatch TaskStatusChanged -> ActivityEntry
    Api-->>Web: 200 Task + ETag "8"
```

## Failure paths

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as PostgreSQL
    Web->>Api: MoveTask {to: Doing} If-Match "7"
    Api->>Domain: TaskTransitions.ForDrag(Backlog, Doing)
    Domain-->>Api: Failure Tasks.InvalidTransition
    Api-->>Web: 409 problem+json Tasks.InvalidTransition
    Web->>Api: MoveTask {to: Doing} If-Match "6" (stale)
    Api->>SQL: load TaskItem (Version 8)
    Api-->>Web: 412 problem+json (reload the task)
    Web->>Api: MoveTask {to: Done} (no If-Match)
    Api-->>Web: 428 problem+json
    Web->>Api: MoveTask {to: Doing} If-Match "8" (blocked task in Review)
    Api->>Domain: TaskItem.ReturnToDoing(by, now)
    Domain-->>Api: Success (backward moves are allowed while blocked)
    Api-->>Web: 200 Task + ETag "9"
```

Moves back to ToDo or Backlog are allowed from every status, Done included (reopen). A task with a Queued or Running agent run
answers 409 `Tasks.AgentRunActive` (ADR 0135).

Every move into Backlog or ToDo removes the assignee (ADR 0158); the 200 body has `assignee` null. The working branch, score, block and
reassignment history stay. The client can clear the assignee on the card at once and roll it back on an error.

A move to Done also queues a sync of the project's repository, if it has one and no sync is pending (ADR 0160). The answer is the same.

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    Web->>Api: MoveTask {to: ToDo} If-Match "9" (task in Doing, assigned)
    Api->>Domain: TaskItem.ReturnToToDo(by, now)
    Domain-->>Api: Success, raises TaskStatusChanged then TaskUnassigned
    Api-->>Web: 200 Task (assignee null) + ETag "10"
    Web->>Api: MoveTask {to: Doing} If-Match "10"
    Api-->>Web: 400 Tasks.AssigneeRequired (assign the task first)
```

A forward move of a blocked task fails with 409 `Tasks.Blocked`; `StartDoing` without an assignee fails with 400 `Tasks.AssigneeRequired`.

## Backlog to ToDo

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as PostgreSQL
    Web->>Api: PromoteTask {refinementRoundId} If-Match "3"
    Api->>SQL: load TaskItem and RefinementRound
    Api->>Domain: RefinementRound.ToReadyRefinement()
    Domain-->>Api: ReadyRefinement (or Refinement.NotReady, 409)
    Api->>Domain: TaskItem.PromoteToToDo(ready, by, now)
    Domain-->>Api: Success, raises TaskStatusChanged, Score = confirmed score, assignee removed
    Api->>SQL: SaveChanges
    Api-->>Web: 200 Task + ETag "4"
```

Reordering inside a column is `UpdateTask {position}` (`TaskItem.Move`), also under `If-Match`.
