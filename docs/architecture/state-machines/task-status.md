# TaskItem status machine

Source: `TaskPilot.Domain.Contracts/Tasks/TaskItems/TaskItem.cs`, `TaskTransitions.cs`. Closes domain-model A-6 (Done), A-11.6, A-11.7, A-11.8 as
implemented. Task 3.1 added the manual Backlog -> ToDo promotion (`PromoteManually`, ADR 0069, which supersedes decision D4 / ADR 0015).

## States

```mermaid
stateDiagram-v2
    [*] --> Backlog : Create
    Backlog --> ToDo : PromoteToToDo(ReadyRefinement)
    Backlog --> ToDo : PromoteManually(Score)
    ToDo --> Doing : StartDoing
    Doing --> Review : SendToReview
    Review --> Doing : ReturnToDoing
    Review --> Done : Complete
    ToDo --> Backlog : ReturnToBacklog / EscalateForMissingContext
    Doing --> Backlog : ReturnToBacklog / EscalateForMissingContext
    Review --> Backlog : ReturnToBacklog / EscalateForMissingContext
    Done --> [*]
```

`Blocked` is not a status: it is the orthogonal `TaskItem.Blocked` (`BlockReason?`) set by `FlagBlocked` and cleared by `ClearBlock`.

## Transition -> command -> event -> guard

Every status change raises `TaskStatusChanged(TaskItemId, From, To, ChangedBy, OccurredAt)`. A failed command changes nothing and raises
nothing. Errors are `TaskErrors` values.

| From -> To | Command | Guards (in order) | Side effects |
|---|---|---|---|
| Backlog -> ToDo | `PromoteToToDo(ready, by, now)` | status is Backlog (`InvalidTransition`); `ready.TaskItemId == Id` (`RoundMismatch`); not blocked (`Blocked`) | `Score = ready.ConfirmedScore` |
| Backlog -> ToDo | `PromoteManually(score, by, now)` (board drag, ADR 0069) | status is Backlog (`InvalidTransition`); actor is human (`ManualPromotionRequiresHuman`); not blocked (`Blocked`) | `Score = score` (a valid `Score`, chosen by the human) |
| ToDo -> Doing | `StartDoing(by, now)` | status ToDo (`InvalidTransition`); `Assignee` set (`AssigneeRequired`); not blocked (`Blocked`) | - |
| Doing -> Review | `SendToReview(by, now)` | status Doing; not blocked | - |
| Review -> Doing | `ReturnToDoing(by, now)` | status Review | allowed while blocked (rework is backwards) |
| Review -> Done | `Complete(by, now)` | status Review; not blocked | `ResolvedAt = now` |
| ToDo/Doing/Review -> Backlog | `ReturnToBacklog(by, now)` | status not Backlog/Done | block, Assignee, Score kept |
| ToDo/Doing/Review -> Backlog | `EscalateForMissingContext(by, now)` | status ToDo, Doing or Review | block, Assignee, Score kept (A-11.7) |

Other rules:

- **Blocked tasks cannot move forward but can go back (A-11.6):** `PromoteToToDo`, `StartDoing`, `SendToReview`, `Complete` fail with
  `Blocked`; `ReturnToDoing`, `ReturnToBacklog`, `EscalateForMissingContext` succeed and keep the block. `FlagBlocked` raises `TaskBlocked`
  (Assignee untouched), `ClearBlock` raises `TaskUnblocked`; `AlreadyBlocked` / `NotBlocked` guard double calls.
- **Done is terminal (A-11.8):** every move fails with `InvalidTransition`; `Move`, `Assign`, `Reassign`, `FlagBlocked` fail with
  `TaskClosed`. There is no reopen.
- **Escalation (A-11.7):** only from ToDo/Doing/Review; Backlog or Done gives `InvalidTransition`.
- `Assign` (first assignment, no event) and `Reassign` (raises `TaskReassigned`) do not change status; both are refused in Done.
- `Move(position)` changes only the fractional `Position` (A-11.5); refused in Done.
- `EditDetails(title, description, now)` (task 3.1, ADR 0071) changes only `Title`/`Description` and `UpdatedAt`; refused in Done
  (`TaskClosed`); title required and trimmed (`TitleRequired`), at most 200 characters (`TitleTooLong`); description trimmed, `null` becomes
  empty, at most 20000 characters (`DescriptionTooLong`). Raises no event.

## Board drag policy: `TaskTransitions.ForDrag(from, to)`

Pure and static; returns `Result<BoardDragCommand>` or `TaskErrors.InvalidTransition`. The API calls it once per drop and then invokes the
named command on the aggregate (the aggregate still enforces its own guards, e.g. blocked, assignee). `MoveTask` adds the score rule
on top (the API, not the policy): `score` is required for Backlog -> ToDo (`Tasks.ScoreRequired`) and rejected on every other move
(`Tasks.ScoreNotAllowed`).

| from \ to | Backlog | ToDo | Doing | Review | Done |
|---|---|---|---|---|---|
| **Backlog** | invalid | **`PromoteManually`** (ADR 0069) | invalid | invalid | invalid |
| **ToDo** | `ReturnToBacklog` | invalid | `StartDoing` | invalid | invalid |
| **Doing** | `ReturnToBacklog` | invalid | invalid | `SendToReview` | invalid |
| **Review** | `ReturnToBacklog` | invalid | `ReturnToDoing` | invalid | `Complete` |
| **Done** | invalid | invalid | invalid | invalid | invalid |

DECISIONs: (1) input is `(from, to)` only; no actor, since who may drag is authorization (API); `PromoteManually` itself refuses an
agent actor. (2) A human drag Backlog -> ToDo is **allowed** since ADR 0069 (it supersedes ADR 0015): the analyst agent is an aid, not a
mandatory gate; the score is chosen by the human. `PromoteToToDo` stays the refinement-based path (`PromoteTask`, not a drag). (3) A drag
never maps to `EscalateForMissingContext` or `PromoteToToDo`. (4) A drop inside the same column (`to` equal to the current status) is not
a transition (`InvalidTransition`, A7); reordering there is `Move` (position only) through `UpdateTask`.

## Cross-aggregate choreography (D5)

Domain events are dispatched in-process, in the same unit of work, by `IDomainEventDispatcher` (design in `messaging.md`; the
dispatcher is real since task 3.4). Handlers write an `ActivityEntry` and invoke follow-up commands; only long-running work
(agent runs) crosses RabbitMQ. The actor of a follow-up command is `Actor.Agent()` unless noted. The activity handlers (rows 8 and 11)
are built (ADR 0089); the follow-up-command handlers (rows 1 to 7) and the agent-run activity (rows 9 and 10) are planned, not built.

| # | Event (aggregate) | Planned in-process handler | Follow-up command | Notes / gaps |
|---|---|---|---|---|
| 1 | `AgentRunStatusChanged` To=Running, Kind=Pipeline (AgentRun) | `StartTaskOnRunStarted` | `TaskItem.StartDoing(Agent)` | Needs ToDo and an Assignee. After `Interrupt` (Queued) then Start again the task is already Doing: `InvalidTransition` is treated as a no-op. |
| 2 | `AgentRunStatusChanged` To=Succeeded, Kind=Pipeline | `SendTaskToReviewOnRunSucceeded` | `TaskItem.SendToReview(Agent)` | Fails with `Blocked` if flagged meanwhile; handler logs, run stays Succeeded. |
| 3 | Analyst run ends Succeeded (built in 3.6) | not an event handler: `AnalystRunHandler` stages the effects and the executor commits them with `Succeed` in one unit of work (ADR 0119) | `RefinementRound.Evaluate(verdict, score, rationale, run)` or `Create`; if Ready: `ToReadyRefinement()` then `TaskItem.PromoteToToDo(ready, Agent)` | See `refinement-round.md`. The verdict comes from `AnalystOutput.isReady`. A failed promotion keeps the round Ready and writes an activity entry; the run still succeeds. |
| 4 | `AgentRunStatusChanged` To=Escalated, `EscalationKind.MissingContext` (D3, WS2) | `HandBackTaskOnMissingContext` (pipeline runs, 3.7/3.8) | `TaskItem.EscalateForMissingContext(Agent)` | Not built in 3.6: the analyst never escalates with MissingContext (it asks questions instead); its escalations are `Blocked` (invalid output after 3 attempts) and `TokenBudget`, and the task simply stays in Backlog. The activity entry comes from `AgentRunFinishedActivityHandler`. |
| 5 | `AgentRunStatusChanged` To=Escalated, any other `EscalationKind` | `FlagTaskBlockedOnRunEscalated` | `TaskItem.FlagBlocked(reason, Agent)` | Assignee unchanged. `AlreadyBlocked` is a no-op. Reason comes from the run's failure reason. |
| 6 | `TaskBlocked` (TaskItem) | `CancelRunOnTaskBlocked` | `AgentRun.Cancel(BlockedBy)` on the active (Queued/Running) run | Cooperative while Running (D3d). After row 5 the run is already terminal: nothing to cancel, no-op. |
| 7 | `TaskReassigned` From=Human, To=Agent (TaskItem) | `QueueRunOnReassignedToAgent` | `AgentRun.Queue(taskId, Pipeline, budget, limits, now)`, then publish `RunAgentRun` after commit | Instruction and branch are already validated by `Reassign`. |
| 8 | `TaskCreated`, `TaskStatusChanged`, `TaskAssigned`, `TaskReassigned`, `TaskBlocked`, `TaskUnblocked`, `CommentAdded` | `TaskCreatedActivityHandler`, `TaskStatusChangedActivityHandler`, `TaskAssignedActivityHandler`, `TaskReassignedActivityHandler`, `TaskBlockedActivityHandler`, `TaskUnblockedActivityHandler`, `CommentAddedActivityHandler` (built, 3.4) | `ActivityEntry.Create(...)` | Types `TaskCreated`, `StatusChanged` (with `score` when the move set it), `Assigned`, `Reassigned`, `Blocked`, `Unblocked`, `CommentAdded`. Data per [activity.md](../../domain/activity.md). |
| 9 | `RefinementRoundEvaluated` | `RecordActivity` | `ActivityEntry` (`RefinementEvaluated`) | Raised only by `Evaluate`. |
| 10 | `AgentRunStatusChanged` (every change) | `RecordActivity` | `ActivityEntry` (`AgentRunStarted` on Running, `AgentRunFinished` on a terminal status) with the run `TokenUsage` | Queued and Interrupt have no `ActivityType`. |
| 11 | `CommentEdited`, `TaskDetailsEdited`, `AttachmentAdded`, `TaskLinkAdded`, `TaskLinkRemoved` (TaskItem, no status effect) | `CommentEditedActivityHandler`, `TaskDetailsEditedActivityHandler`, `AttachmentAddedActivityHandler`, `TaskLinkAddedActivityHandler`, `TaskLinkRemovedActivityHandler` (built, 3.4) | `ActivityEntry.Create(...)` | Types `CommentEdited`, `DetailsEdited`, `AttachmentAdded`, `LinkAdded`, `LinkRemoved`. No follow-up command: none changes status, the assignee or the blocked flag (links are informative, ADR 0017). |

Gaps found against the code (DECISION / request; none change a domain rule):

- **G1** `AgentRun.Queue` raises no event, so nothing says "run created". Row 7 queues directly. If an activity "run queued" is wanted,
  WS2 must raise an event.
- **G2** `TaskReassigned` Agent -> Human has no row in D5: an active run would keep going. DECISION proposed: same handler as row 6
  (`AgentRun.Cancel(By)` when To is human). Request to lead / WS5.
- **G7** Row 1 uses `StartDoing`, which is valid only from ToDo. A Human -> Agent reassignment of a task in Review (rework) or Backlog queues a run whose handler gets `InvalidTransition`; the run still works and the board stays in its column. DECISION: accepted for now, revisit with task 2.7 handlers (rework would need a Review -> Doing command).
- **G3** `TaskUnblocked` has no follow-up: a cancelled run is not re-queued. DECISION: no auto-resume; a human reassigns.
- **G4** (activity side CLOSED in 3.4; agent-run side still OPEN for 3.7) `Assign` (first assignment) now raises `TaskAssigned`, and
  `TaskAssignedActivityHandler` writes the `Assigned` entry. No handler queues an agent run for it: a task first assigned to the Agent
  still starts no run; only Human -> Agent `Reassign` does (row 7). Task 3.7 decides: a `QueueRunOnAssignedToAgent` handler on
  `TaskAssigned`, or the API doing `Assign` then `Reassign`.
- **G5** Rows 1 and 2 apply to `Kind=Pipeline` only; Analyst runs touch task status only through rows 3 and 4.
- **G6** `ActivityType` lacks values for run queued / interrupted (see G1 and the WS2 `Interrupt`).
