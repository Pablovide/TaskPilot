# ADR 0016 - Done is a terminal task status

- Status: Superseded by 0135
- Date: 2026-10-20

## Context

Domain-model A-11.8 left open whether a finished task can be reopened.

## Decision

Done is terminal: every move fails with `InvalidTransition`, and `Move`, `Assign`, `Reassign`, `FlagBlocked` fail with `TaskClosed`. No reopen command exists.

## Options considered

- Reopen Done -> Review/Doing: rejected, it breaks `ResolvedAt` and metrics; a follow-up task is created instead.
- Allow only an Admin to reopen: rejected, not requested.

## Consequences

Mistakes after Done need a new task linked with `AddLink`. Covered by `DoneIsTerminalForEveryMove`.
