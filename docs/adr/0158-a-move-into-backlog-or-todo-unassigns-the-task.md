# ADR 0158 - A move into Backlog or ToDo unassigns the task

- Status: Accepted
- Date: 2026-12-27
- Amends: [0135](0135-move-back-from-any-status.md) (`ReturnToToDo` and `ReturnToBacklog` kept the assignee) and
  [0017](0017-blocked-tasks-go-back-only.md) (`ReturnToBacklog` kept it for a blocked task)
- Relates to: [0127](0127-agent-handover-service.md) (hand-back to the delegator), [0069](0069-manual-backlog-to-todo-promotion.md)

## Context

Backlog and ToDo are the columns of work nobody is doing. Since ADR 0135 a task can return to them from any status, but it kept its
assignee, so the board showed work as taken when it was free. The product owner decided that a task in these columns starts
without an assignee.

One path needs the opposite. When a pipeline run escalates for missing context, the task goes to Backlog and must reach the human who
delegated it, with the agent's question as the note.

## Decision

- Every transition into Backlog or ToDo sets `Assignee = null`, whatever the source status and whoever moves the task:
  `ReturnToBacklog`, `ReturnToToDo` (both also when they reopen a Done task), `PromoteManually` and `PromoteToToDo`, which the analyst
  also calls.
- The rule lives once, in `TaskItem`: the private `MoveTo`, which every transition uses, calls the private `ClearAssignee`.
- When there was an assignee, the task raises `TaskUnassigned(TaskItemId, From, By, Reason, OccurredAt)` after `TaskStatusChanged`, with
  the same actor and time. `Reason` is `MovedToBacklog` or `MovedToToDo`. An unassigned task raises nothing.
- It is not a reassignment: it has no note and no branch and is not in the hand-over history. The working branch, score, block and
  that history stay.
- **Exception:** `EscalateForMissingContext` keeps the assignee and raises no `TaskUnassigned` (`keepAssignee: true` in the code). The
  hand-back handler then reassigns the task from the agent to the delegator. Without a delegator the agent keeps it, as before.
- A failed command changes nothing, the assignee included. All other transitions keep the assignee.

## Options considered

- Clear the assignee in the API: rejected, the Worker's promotion would not follow the rule.
- Clear it in a handler of `TaskStatusChanged`: rejected, the aggregate would break its own rule until the handler ran.
- Escalate with the rule and let the handler assign the delegator afterwards: rejected. `Reassign` needs a current assignee and
  records from whom the task came; the note with the question would have no place in a first assignment.
- Reuse `TaskReassigned` with an empty target: rejected, its consumers expect a new assignee.

## Consequences

- ToDo to Doing normally needs an assignment first (`Tasks.AssigneeRequired`), so the assign dialog of the board becomes the usual path. A
  hand-over to the agent from ToDo uses the first-assignment path of ADR 0127.
- A task can still be assigned while it is in Backlog or ToDo. Promoting an assigned Backlog task removes that assignee.
- `RetryAgentRun` answers `Tasks.AgentNotAssigned` once a human has moved the task back, because the agent no longer has it. A new
  hand-over is the way to continue.
- Moves with an active run stay refused (ADR 0135), so a run never loses its assignee to a human move.
- **Pending:** the timeline does not show the unassignment yet. The activity type `Unassigned` needs a new value in the check constraint
  `CK_ActivityEntries_Type`, that is, a migration, which this batch may not make. The event is raised and has no handler.
- Tasks stored before this change keep their assignee until their next move.
