# ADR 0017 - A blocked task may move backwards but not forwards

- Status: Accepted (amended by [0158](0158-a-move-into-backlog-or-todo-unassigns-the-task.md): `ReturnToBacklog` removes the Assignee)
- Date: 2026-10-20

## Context

A-11.6: a task flagged blocked must not progress, but humans and the agent must be able to pull it back.

## Decision

While `Blocked` is set, `PromoteToToDo`, `StartDoing`, `SendToReview` and `Complete` fail with `TaskErrors.Blocked`. `ReturnToDoing`, `ReturnToBacklog` and `EscalateForMissingContext` are allowed and keep the block, Assignee and Score. The Assignee is unchanged by `FlagBlocked`; a handler of `TaskBlocked` cancels the active run.

## Options considered

- Block every command: rejected, a blocked task could not be returned or reworked.
- Clear the block on any backward move: rejected, the reason would be lost silently.

## Consequences

A block survives a trip to Backlog and must be cleared with `ClearBlock`. Escalation only from ToDo/Doing/Review (A-11.7).
