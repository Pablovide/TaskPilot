# WS3 report - task transitions, refinement round, choreography

## Summary

Verified A-11.6/7/8 and A-6 "Done" against the code (all match D4, no rule changed), added the pure `TaskTransitions.ForDrag` board-drag
policy with an exhaustive test, wrote the two state-machine documents and ADRs 0015-0019. The cross-aggregate choreography table (D5) is
corrected against the real events and lists the gaps found. No file of `Agents/Runs/**` or `Agents/Refinement/**` was touched.

## Files

- `src/TaskPilot.Domain/Tasks/TaskItems/TaskTransitions.cs` (new), `BoardDragCommand.cs` (new)
- `src/TaskPilot.Domain.Tests/Tasks/TaskItems/TaskTransitionsTests.cs` (new), `TaskItemEscalateTests.cs` (+1 test)
- `docs/architecture/state-machines/task-status.md`, `refinement-round.md`
- `docs/adr/0015-board-drag-policy-task-transitions.md` (Proposed), `0016-done-is-terminal.md`, `0017-blocked-tasks-go-back-only.md`,
  `0018-domain-events-then-in-process-handlers.md`, `0019-refinement-round-lifecycle.md` (Accepted)
- this report

## Decisions implemented

- D4: A-11.6 (blocked: forward commands fail with `Blocked`, `ReturnToDoing`/`ReturnToBacklog`/`EscalateForMissingContext` allowed), A-11.7
  (escalation only ToDo/Doing/Review, Assignee and Score kept), A-11.8 (Done terminal) and A-6 "Done" (no assign/reassign) confirmed as
  implemented; `TaskTransitions.ForDrag(from, to)` returns `Result<BoardDragCommand>` or `TaskErrors.InvalidTransition`; Backlog -> ToDo drag
  is invalid (ADR 0015 Proposed).
- D5: documented in `task-status.md`, corrected against the code (10 rows, gaps G1-G6).

## Tests added

- `TaskTransitionsTests`: all 25 (from, to) pairs against the expected table, Backlog -> ToDo rejected, Done/same-column invalid,
  unknown status throws (32 cases).
- `TaskItemEscalateTests.EscalateWhileBlockedKeepsTheBlock` (the one uncovered A-11.6/7 combination).

## Verification (from `src/`)

- `dotnet build TaskPilot.slnx -c Release`: 0 warnings, 0 errors.
- `dotnet format TaskPilot.slnx --verify-no-changes`: clean.
- `dotnet test TaskPilot.slnx -c Release`: 823 passed, 0 failed (baseline 790 + 33 new).

## DECISION items

1. `ForDrag` input is `(from, to)` only; no actor (authorization is the API's job). Recorded as a `// DECISION:` in `TaskTransitions.cs`.
2. A drag never maps to `EscalateForMissingContext` or `PromoteToToDo`; same-column drop is `Move`.
3. Follow-up commands that fail for business reasons (`InvalidTransition`, `Blocked`, `AlreadyBlocked`) are no-ops plus an ActivityEntry
   (ADR 0018).
4. G2: `TaskReassigned` Agent -> Human should cancel the active run (not in D5). G3: no auto-resume on `TaskUnblocked`.
5. G4: first `Assign` raises no event, so assigning to the Agent starts no run.
6. R1-R5 in `refinement-round.md` (next round is `Create`d after `Evaluate(NeedsAnotherRound)`; max rounds leaves task in Backlog).

## Requests for changes outside owned files

- Lead: `EfUnitOfWork` must call `IDomainEventDispatcher` before clearing events (needed by ADR 0018).
- WS2: `AgentRun.Queue` raises no event (G1); `ActivityType` has no value for run queued / interrupted (G6, `ActivityType` is in my area but
  the enum change is deferred until WS2 fixes the events).
- Lead / product: confirm ADR 0015 (humans cannot skip refinement); decide G2/G4.
- Lead-owned `docs/domain/rule-coverage.md`: add T-32 (`EscalateWhileBlockedKeepsTheBlock`) and the new `TaskTransitionsTests` rows.
