# TaskItem status machine

Source: `TaskPilot.Domain.Contracts/Tasks/TaskItems/TaskItem.cs`, `TaskTransitions.cs`. Closes domain-model A-6 (Done), A-11.6, A-11.7, A-11.8 as
implemented. Task 3.1 added the manual Backlog -> ToDo promotion (`PromoteManually`, ADR 0069, which supersedes decision D4 / ADR 0015).
The post-3.8 batch added the backward moves to ToDo and Backlog, Done included (ADR 0135, which supersedes ADR 0016), and made the
reassignment context note optional (ADR 0137). Since ADR 0158 every move into Backlog or ToDo unassigns the task.

## States

```mermaid
stateDiagram-v2
    [*] --> Backlog : Create
    Backlog --> ToDo : PromoteToToDo(ReadyRefinement)
    Backlog --> ToDo : PromoteManually(Score?)
    ToDo --> Doing : StartDoing
    Doing --> Review : SendToReview
    Review --> Doing : ReturnToDoing
    Review --> Done : Complete
    ToDo --> Backlog : ReturnToBacklog / EscalateForMissingContext
    Doing --> Backlog : ReturnToBacklog / EscalateForMissingContext
    Review --> Backlog : ReturnToBacklog / EscalateForMissingContext
    Doing --> ToDo : ReturnToToDo
    Review --> ToDo : ReturnToToDo
    Done --> ToDo : ReturnToToDo (reopen)
    Done --> Backlog : ReturnToBacklog (reopen)
```

`Blocked` is not a status: it is the orthogonal `TaskItem.Blocked` (`BlockReason?`) set by `FlagBlocked` and cleared by `ClearBlock`.

## Transition -> command -> event -> guard

Every status change raises `TaskStatusChanged(TaskItemId, From, To, ChangedBy, OccurredAt)`. A failed command changes nothing and raises
nothing. Errors are `TaskErrors` values.

A move into Backlog or ToDo also sets `Assignee = null` and, when there was an assignee, raises
`TaskUnassigned(TaskItemId, From, By, Reason, OccurredAt)` right after the `TaskStatusChanged`, with the same actor and time
(ADR 0158). `Reason` is `MovedToBacklog` or `MovedToToDo`. "Unassigned" in the table means this.

| From -> To | Command | Guards (in order) | Side effects |
|---|---|---|---|
| Backlog -> ToDo | `PromoteToToDo(ready, by, now)` | status is Backlog (`InvalidTransition`); `ready.TaskItemId == Id` (`RoundMismatch`); not blocked (`Blocked`) | `Score = ready.ConfirmedScore`; unassigned |
| Backlog -> ToDo | `PromoteManually(score, by, now)` (board drag, ADR 0069) | status is Backlog (`InvalidTransition`); actor is human (`ManualPromotionRequiresHuman`); not blocked (`Blocked`); `score` or an existing score (`ScoreRequired`) | `Score = score`, or the existing one is kept when `score` is null; unassigned |
| ToDo -> Doing | `StartDoing(by, now)` | status ToDo (`InvalidTransition`); `Assignee` set (`AssigneeRequired`); not blocked (`Blocked`) | - |
| Doing -> Review | `SendToReview(by, now)` | status Doing; not blocked | - |
| Review -> Doing | `ReturnToDoing(by, now)` | status Review | allowed while blocked (rework is backwards) |
| Review -> Done | `Complete(by, now)` | status Review; not blocked | `ResolvedAt = now` |
| Doing/Review/Done -> ToDo | `ReturnToToDo(by, now)` | status Doing, Review or Done (`InvalidTransition`) | unassigned; block, Score, branch and hand-over history kept; from Done `ResolvedAt = null` |
| ToDo/Doing/Review/Done -> Backlog | `ReturnToBacklog(by, now)` | status not Backlog | unassigned; block, Score, branch and hand-over history kept; from Done `ResolvedAt = null` |
| ToDo/Doing/Review -> Backlog | `EscalateForMissingContext(by, now)` | status ToDo, Doing or Review | **Assignee kept, no `TaskUnassigned`** (the exception of ADR 0158); block, Score, branch kept (A-11.7) |

Other rules:

- **Blocked tasks cannot move forward but can go back (A-11.6):** `PromoteToToDo`, `StartDoing`, `SendToReview`, `Complete` fail with
  `Blocked`; `ReturnToDoing`, `ReturnToToDo`, `ReturnToBacklog`, `EscalateForMissingContext` succeed and keep the block. `FlagBlocked` raises `TaskBlocked`
  (Assignee untouched; the block records whether the agent set it, `BlockReason.SetByAgent`, ADR 0138), `ClearBlock` raises `TaskUnblocked`; `AlreadyBlocked` / `NotBlocked` guard double calls.
- **Unassigned in Backlog and ToDo (ADR 0158):** the rule holds for every source status and every caller: a human move, the reopening
  of Done, both promotions, the analyst's automatic one included. It is applied once, in the private `MoveTo` / `ClearAssignee` of
  `TaskItem`. It is not a reassignment: no note, no branch, no entry in `Reassignments`. ToDo -> Doing therefore normally needs a
  new assignment first (`AssigneeRequired`), and a hand-over to the agent takes the first-assignment path (G4). A task assigned
  while it is in Backlog or ToDo keeps that assignee until its next move into one of the two.
- **Done is closed until reopened (ADR 0135):** only `ReturnToToDo` and `ReturnToBacklog` leave it. Every forward move and the
  escalation fail with `InvalidTransition`; `Move`, `EditDetails`, `Assign`, `Reassign`, `FlagBlocked` fail with `TaskClosed`.
  Done is reached only from Review.
- **Active agent run (ADR 0135):** the human move (`MoveTask`) of a task with a Queued or Running run of any kind is refused with
  409 `Tasks.AgentRunActive` by the application, after `Projects.Archived`. The pipeline's own moves are not affected.
- **Escalation (A-11.7):** only from ToDo/Doing/Review; Backlog or Done gives `InvalidTransition`. It keeps the assignee, so that row 4
  below can reassign the task from the agent to the human who delegated it (`Reassign` needs a current assignee).
- `Assign` (no current assignee; raises `TaskAssigned`, records no `Reassignment`) and `Reassign` (raises `TaskReassigned`) do not change status; both are refused in Done.
  `Reassign` takes an optional context note (blank is stored as null, ADR 0137); it still needs a working branch and, for human to
  agent, an instruction.
- `RemoveAttachment(id, by, now)` (ADR 0136) is allowed in every status, Done included, and raises `AttachmentRemoved`.
- `Move(position)` changes only the fractional `Position` (A-11.5); refused in Done.
- `EditDetails(title, description, now)` (task 3.1, ADR 0071) changes only `Title`/`Description` and `UpdatedAt`; refused in Done
  (`TaskClosed`); title required and trimmed (`TitleRequired`), at most 200 characters (`TitleTooLong`); description trimmed, `null` becomes
  empty, at most 20000 characters (`DescriptionTooLong`). Raises no event.

## Board drag policy: `TaskTransitions.ForDrag(from, to)`

Pure and static; returns `Result<BoardDragCommand>` or `TaskErrors.InvalidTransition`. The API calls it once per drop and then invokes the
named command on the aggregate (the aggregate still enforces its own guards, e.g. blocked, assignee). `MoveTask` adds the score rule
on top: `score` is needed for Backlog -> ToDo only when the task has none (`Tasks.ScoreRequired`, raised by the aggregate) and
rejected on every other move (`Tasks.ScoreNotAllowed`, API).

| from \ to | Backlog | ToDo | Doing | Review | Done |
|---|---|---|---|---|---|
| **Backlog** | invalid | **`PromoteManually`** (ADR 0069) | invalid | invalid | invalid |
| **ToDo** | `ReturnToBacklog` | invalid | `StartDoing` | invalid | invalid |
| **Doing** | `ReturnToBacklog` | `ReturnToToDo` | invalid | `SendToReview` | invalid |
| **Review** | `ReturnToBacklog` | `ReturnToToDo` | `ReturnToDoing` | invalid | `Complete` |
| **Done** | `ReturnToBacklog` (reopen) | `ReturnToToDo` (reopen) | invalid | invalid | invalid |

DECISIONs: (1) input is `(from, to)` only; no actor, since who may drag is authorization (API); `PromoteManually` itself refuses an
agent actor. (2) A human drag Backlog -> ToDo is **allowed** since ADR 0069 (it supersedes ADR 0015): the analyst agent is an aid, not a
mandatory gate; the score is chosen by the human. `PromoteToToDo` stays the refinement-based path (`PromoteTask`, not a drag). (3) A drag
never maps to `EscalateForMissingContext` or `PromoteToToDo`. (4) A drop inside the same column (`to` equal to the current status) is not
a transition (`InvalidTransition`, A7); reordering there is `Move` (position only) through `UpdateTask`.

## Cross-aggregate choreography (D5)

Domain events are dispatched in-process, in the same unit of work, by `IDomainEventDispatcher` (design in `messaging.md`; the
dispatcher is real since task 3.4). Handlers write an `ActivityEntry` and invoke follow-up commands; only long-running work
(agent runs) crosses RabbitMQ. The actor of a follow-up command is `Actor.Agent()` unless noted. The activity handlers (rows 8 and 11)
are built (ADR 0089); the follow-up-command handlers of rows 1, 2, 4, 5 and 6 are built in 3.7/3.8 (`Domain.Impl/Agents/Choreography`,
ADR 0127/0128); row 7 is not a handler but the hand-over service (ADR 0127). The choreography handlers ignore Analyst runs (G5), are
idempotent (a task already moved is a silent no-op), and never roll back the run: a business failure (for example the task was
flagged Blocked meanwhile) is a Warning in the agent-run log plus a `followUp` (`not-applied:<code>`) on the run's
`AgentRunFinished` entry (P5). On the same run, `AddRunSummaryOnPipelineRunFinished` writes the run summary once per terminal
Pipeline run (C15, ADR 0128).

| # | Event (aggregate) | In-process handler | Follow-up command | Notes / gaps |
|---|---|---|---|---|
| 1 | `AgentRunStatusChanged` To=Running, Kind=Pipeline (AgentRun) | `StartTaskOnRunStarted` | `TaskItem.StartDoing(Agent)` | Built. Only when the task is in ToDo and assigned to the agent. After `Interrupt` (Queued) then Start again the task is already Doing: `InvalidTransition` is a silent no-op; any other failure is logged with a `followUp`. |
| 2 | `AgentRunStatusChanged` To=Succeeded, Kind=Pipeline | `SendTaskToReviewOnRunSucceeded` | `TaskItem.SendToReview(Agent)` | Built. Fails with `Tasks.Blocked` if flagged meanwhile: Warning `Choreography.SendToReviewNotApplied`, `followUp` `not-applied:Tasks.Blocked`, the run stays Succeeded with its proposal. `InvalidTransition` (already moved) is a no-op. |
| 3 | Analyst run ends Succeeded (built in 3.6) | not an event handler: `AnalystRunHandler` stages the effects and the executor commits them with `Succeed` in one unit of work (ADR 0119) | `RefinementRound.Evaluate(verdict, score, rationale, run)` or `Create`; if Ready: `ToReadyRefinement()` then `TaskItem.PromoteToToDo(ready, Agent)` | See `refinement-round.md`. The verdict comes from `AnalystOutput.isReady`. A failed promotion keeps the round Ready and writes an activity entry; the run still succeeds. |
| 4 | `AgentRunStatusChanged` To=Escalated, `EscalationKind.MissingContext` (D3, WS2) | `HandBackTaskOnMissingContext` (pipeline runs, 3.7/3.8) | `TaskItem.EscalateForMissingContext(Agent)`, then `TaskItem.Reassign(delegator, Agent, note)` | Built, Pipeline runs only (the analyst asks questions instead and never escalates with MissingContext). The task goes back to Backlog and to the human who last handed it to the agent (the delegator); the note is the run headline plus the planner's question (at most 4000 characters), the branch is kept, no instruction. The escalation keeps the assignee (ADR 0158), so there is no `TaskUnassigned`. Without a delegator the task stays with the agent and the `followUp` records it. |
| 5 | `AgentRunStatusChanged` To=Escalated, any other `EscalationKind` | `FlagTaskBlockedOnRunEscalated` | `TaskItem.FlagBlocked(reason, Agent)` | Built. Assignee unchanged. Already blocked is a no-op (the human reason is kept). Reason is the run's failure reason. |
| 6 | `TaskBlocked` (TaskItem) | `CancelRunOnTaskBlocked` | `AgentRun.RequestCancellation(BlockedBy)` on each active (Queued/Running) Pipeline run | Built. Only for a block by a human; an agent block (row 5) is a no-op because the run is already terminal. Queued: cancelled at once; Running: cooperative through the 3.6 cancellation watcher (D3d). |
| 7 | AssignTask to the agent (not an event) | not a handler: `AgentHandoverService` (`IAgentAssignment`, ADR 0127) | `TaskItem.Assign(caller)` for a first assignment, `TaskItem.Reassign(Agent, caller, note, instruction, branch)` and `AgentRun.Queue(taskId, Pipeline, provider budget, limits with the configured profile, caller)` in ONE unit of work, then publish `RunAgentRun` after commit | Built. Answers 202 with the run. The P3 pre-checks (409 in order: archived, provider, repository synced, ToDo/Doing, not blocked, no active run) run before the domain; the filtered-index race maps to `Agents.RunAlreadyActive`. |
| 8 | `TaskCreated`, `TaskStatusChanged`, `TaskAssigned`, `TaskReassigned`, `TaskBlocked`, `TaskUnblocked`, `CommentAdded` | `TaskCreatedActivityHandler`, `TaskStatusChangedActivityHandler`, `TaskAssignedActivityHandler`, `TaskReassignedActivityHandler`, `TaskBlockedActivityHandler`, `TaskUnblockedActivityHandler`, `CommentAddedActivityHandler` (built, 3.4) | `ActivityEntry.Create(...)` | Types `TaskCreated`, `StatusChanged` (with `score` when the move set it), `Assigned`, `Reassigned`, `Blocked`, `Unblocked`, `CommentAdded`. Data per [activity.md](../../domain/activity.md). |
| 9 | `RefinementRoundEvaluated` | `RecordActivity` | `ActivityEntry` (`RefinementEvaluated`) | Raised only by `Evaluate`. |
| 10 | `AgentRunStatusChanged` (every change) | `RecordActivity` | `ActivityEntry` (`AgentRunStarted` on Running, `AgentRunFinished` on a terminal status) with the run `TokenUsage` | Queued and Interrupt have no `ActivityType`. |
| 11 | `CommentEdited`, `TaskDetailsEdited`, `AttachmentAdded`, `TaskLinkAdded`, `TaskLinkRemoved` (TaskItem, no status effect) | `CommentEditedActivityHandler`, `TaskDetailsEditedActivityHandler`, `AttachmentAddedActivityHandler`, `TaskLinkAddedActivityHandler`, `TaskLinkRemovedActivityHandler` (built, 3.4) | `ActivityEntry.Create(...)` | Types `CommentEdited`, `DetailsEdited`, `AttachmentAdded`, `LinkAdded`, `LinkRemoved`. No follow-up command: none changes status, the assignee or the blocked flag (links are informative, ADR 0017). |
| 12 | `AgentRunStatusChanged` To=Running, Pipeline run with `Trigger = Retry` (post-3.8) | `ReturnToDoingOnRetry` | `TaskItem.ReturnToDoing(Agent)` when the task is in Review | Built (ADR 0141). On ToDo the StartDoing rule applies; on Doing nothing moves. |
| 13 | `TaskStatusChanged` To=Done | `QueueRepositorySyncOnTaskDone` (`Domain.Impl/Projects/Repositories`) | `Project.MarkSyncQueued(link, OccurredAt)` in the move's unit of work, `SyncRepository` published after the commit (ADR 0159) | No link or archived project: no-op. A link already Queued or Syncing and not stale: coalesced, the link is not written and nothing is published. Both cases write a `RepositorySyncRequested` entry (ADR 0161). Rules in [git.md](../git.md). The move to Done never fails because of the sync. |
| 14 | `TaskUnassigned` | `TaskUnassignedActivityHandler` | `ActivityEntry.Create(...)` | Type `Unassigned` with the former assignee and the reason ([activity.md](../../domain/activity.md), ADR 0161). |

Gaps found against the code (DECISION / request; none change a domain rule):

- **G1** `AgentRun.Queue` raises no event, so nothing says "run created". Row 7 queues directly. If an activity "run queued" is wanted,
  WS2 must raise an event.
- **G2** RESOLVED (P3, ADR 0127): Agent -> Human never cancels a run implicitly. While a Queued or Running run exists the
  reassignment is refused with 409 `Tasks.AgentRunActive`; the human cancels the run first.
- **G7** RESOLVED (P3, ADR 0127): the hand-over is allowed only from ToDo or Doing (409 `Tasks.AgentHandoverNotAllowed` from
  Backlog, Review or Done), so row 1 always finds ToDo (moved to Doing) or Doing (no-op).
- **G3** `TaskUnblocked` has no follow-up: a cancelled run is not re-queued. DECISION: no auto-resume; a human reassigns.
- **G4** RESOLVED (P3, ADR 0127): a first assignment to the agent is the API doing `Assign(caller)` then `Reassign(Agent)` in
  the hand-over's unit of work (no context note is needed, ADR 0137), so the timeline shows `Assigned` then
  `AgentHandover` and it runs the same pre-checks and queues the same run as any hand-over. No handler on `TaskAssigned`.
- **G5** Rows 1 and 2 apply to `Kind=Pipeline` only; Analyst runs touch task status only through rows 3 and 4.
- **G6** `ActivityType` lacks values for run queued / interrupted (see G1 and the WS2 `Interrupt`). Per stage, the timeline now has
  `AgentStageCompleted` (C14, [activity.md](../../domain/activity.md)).
