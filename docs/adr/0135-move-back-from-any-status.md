# ADR 0135 - Tasks move back to ToDo or Backlog from any status; Done can be reopened

- Status: Accepted (amended by [0158](0158-a-move-into-backlog-or-todo-unassigns-the-task.md): both commands remove the assignee)
- Date: 2026-12-07
- Supersedes: [0016](0016-done-is-terminal.md); amends [0069](0069-manual-backlog-to-todo-promotion.md) (transition table, score rule)

## Context

Done was terminal (ADR 0016) and a task could only go backwards to Backlog, or from Review to Doing. A wrong completion needed a
new task, and a task started too early could not simply return to ToDo.

## Decision

- New `TaskItem.ReturnToToDo(by, now)` from Doing, Review and Done. `ReturnToBacklog` now also accepts Done. Both keep the block,
  score and working branch (and kept the assignee until ADR 0158); from Done they clear `ResolvedAt`. Both raise `TaskStatusChanged`.
- `TaskTransitions.ForDrag` gains `BoardDragCommand.ReturnToToDo = 6`; the table is in `state-machines/task-status.md`. It replaces
  the transition table of ADR 0069 (lineage of ADR 0015); the manual Backlog -> ToDo rule of ADR 0069 stays.
- `PromoteManually(Score?)`: the score is required only when the task has none (`Tasks.ScoreRequired`, now raised by the domain).
- ADR 0017 restated: a blocked task cannot move forward; moves to ToDo or Backlog are backward, so they are allowed.
- Done is reached only from Review. `Move`, `EditDetails`, `Assign`, `Reassign` and `FlagBlocked` still refuse a Done task.
- The human move of a task with a Queued or Running agent run is refused with 409 `Tasks.AgentRunActive`, after
  `Projects.Archived` and before the domain rules. This is an application rule; the pipeline's own moves are not affected, and a
  same-column reorder is not refused.

## Options considered

- Keep Done terminal and create follow-up tasks: rejected, it loses the task's history for a simple correction.
- Cancel the active run implicitly: rejected, as for reassignment (ADR 0127), the human cancels first.

## Consequences

`ResolvedAt` reflects only the current completion; earlier ones remain in the activity timeline. The domain does not forbid the agent
from calling the new commands; only humans reach them through the API.
