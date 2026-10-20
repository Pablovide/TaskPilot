# ADR 0013 - Cancel while Running is cooperative

- Status: Accepted
- Date: 2026-10-20

## Context
A Running run is executed by a worker outside the transaction. `Cancel` must be accepted from Running (a blocked task cancels
its run) but cannot interrupt an LLM call.

## Decision
`Cancel` only changes the status. The worker checks the status between stages and before persisting a result and stops when it
is no longer Running. Results of a cancelled run are rejected by the aggregate (`NotRunning`/`InvalidTransition`). No
"Cancelling" state is added.

## Options considered
- Add a Cancelling state: rejected, more transitions for little benefit; stages are short.
- Abort the worker task through a token from the API: rejected, needs a cross-process channel (not in D7).

## Consequences
A cancelled run may finish its current stage call before stopping and its tokens are lost from the totals. Acceptable cost.
