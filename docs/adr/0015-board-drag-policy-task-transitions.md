# ADR 0015 - Board drag maps to commands through TaskTransitions

- Status: Superseded by [ADR 0069](0069-manual-backlog-to-todo-promotion.md) (Backlog -> ToDo rule only; the rest of the drag policy stands)
- Date: 2026-10-20
- Note: the rule "Backlog -> ToDo is not a drag" is superseded by [ADR 0069](0069-manual-backlog-to-todo-promotion.md).

## Context

The board lets users drag a card between the five fixed columns. The API needs one entry point that says which TaskItem command a drop means.

## Decision

Add the pure static `TaskTransitions.ForDrag(from, to)` returning a `BoardDragCommand` or `TaskErrors.InvalidTransition`. Backlog -> ToDo is not a drag: it only happens through `PromoteToToDo` (analyst or human-confirmed ready round), so a score is always confirmed first. The mapping uses (from, to) only; authorization stays in the API.

## Options considered

- Let a human drag Backlog -> ToDo (calls `PromoteToToDo` or a new command): rejected, there is no `ReadyRefinement` and the task would have no confirmed score.
- Per-endpoint mapping in the API: rejected, the table would be duplicated and untested in the domain.
- Derive from `TaskItem` guards by trial: rejected, ambiguous (Review -> Doing vs Backlog) and side-effecting.

## Consequences

Exhaustive table test over all 25 pairs. Confirm with the product owner that humans cannot skip refinement (hence Proposed).
