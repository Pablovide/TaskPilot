# ADR 0044 - Run cancellation as a sub-resource and one active run per task

- Status: Accepted
- Date: 2026-10-22

## Context
Cancellation is cooperative (ADR 0013): the status flips and the worker stops later. R5 asks for action sub-resources, not RPC
verbs. The analyst trigger could be called twice, queueing two concurrent runs for the same task.

## Decision
`POST /agent-runs/{runId}/cancellation` calls `AgentRun.Cancel(by, now)` with the caller as actor and answers `202` with the
run (R7), since the worker may still be finishing. Cancelling a terminal run is `409 Agents.InvalidTransition`. The analyst
trigger `POST /tasks/{taskId}/analyst-runs` is refused with `409 Agents.RunAlreadyActive` while a Queued or Running run exists
for the task (`IAgentRunRepository.GetActiveByTask`). The analyst is also refused with `409 Refinement.MaxRoundsReached` when
the task used its rounds.

## Options considered
- `DELETE /agent-runs/{runId}`: rejected, the run is history and stays readable.
- `POST /agent-runs/{runId}:cancel` or `/cancel`: rejected, RPC verb in the path (R5).
- Allow concurrent runs per task: rejected, two analysts would create competing rounds.

## Consequences
`Agents.RunAlreadyActive` is not a domain error today; the guard lives in the API layer until the lead decides whether to add
it to `AgentErrors` (request in the WS4 report). Cancelling is idempotent only for a repeated call on an already cancelled run
if the application maps that to success; the contract returns 409 and the client treats it as done.
