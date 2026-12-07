# ADR 0069 - Manual Backlog to ToDo promotion

- Status: Accepted (transition table and score rule amended by 0135)
- Date: 2026-11-16
- Supersedes: [0015](0015-board-drag-policy-task-transitions.md) (only the rule "Backlog -> ToDo is not a drag")

## Context

ADR 0015 made `PromoteToToDo(ReadyRefinement)` the only way out of Backlog, so a score always came from a confirmed refinement round. In practice a person often knows the score and the analyst agent is slow or unavailable; blocking the drag made the board unusable without the agent (task 3.1, K6). The product owner decided the analyst becomes an aid, not a mandatory gate.

## Decision

- New `TaskItem.PromoteManually(Score score, Actor by, DateTimeOffset now)`, valid only from Backlog. Guards in order: status is Backlog (`Tasks.InvalidTransition`), the actor is human (`Tasks.ManualPromotionRequiresHuman`), the task is not blocked (`Tasks.Blocked`, ADR 0017). It sets `Score`, moves to ToDo and raises `TaskStatusChanged` exactly like `PromoteToToDo`.
- New `BoardDragCommand.PromoteManually`; `TaskTransitions.ForDrag(Backlog, ToDo)` returns it. The mapping still depends only on (from, to).
- `MoveTask` carries an optional `score`: required for Backlog -> ToDo (`Tasks.ScoreRequired`), a valid `Score` (`Common.ScoreInvalid`), rejected on every other move (`Tasks.ScoreNotAllowed`, 400) so a client never believes it was stored.
- `PromoteToToDo` and `PromoteTask` (refinement-based) stay as the second path. If a task already left Backlog by hand, `PromoteTask` answers 409 `Tasks.InvalidTransition`. An open refinement round on a manually promoted task is left as is; task 3.6 decides what to do with it.

## Options considered

- Keep the drag forbidden and ask for a refinement first: rejected, it blocks the human flow when the agent is off.
- A drag without a score (default score): rejected, the score drives planning; an invented default would be wrong data.
- Reuse `PromoteToToDo` with a fake `ReadyRefinement`: rejected, the proof type exists to guarantee a real round.

## Consequences

The ForDrag matrix has six commands and the state machine diagram a second Backlog -> ToDo edge. Scores can now come from a person without a round; activity and task 3.6 must not assume a round exists for every ToDo task.
