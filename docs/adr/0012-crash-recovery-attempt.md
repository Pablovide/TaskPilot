# ADR 0012 - Crash recovery: Attempt and Interrupt

- Status: Accepted
- Date: 2026-10-20

## Context
A worker can crash or a message can be redelivered while a run is Running. Start only allows Queued -> Running, so such a run
was stuck.

## Decision
Add `Attempt` (int, 0 on creation, incremented by `Start`) and `RunLimits.MaxAttempts` (default 3, column
`LimitsMaxAttempts`). `Interrupt(now)`: Running -> Queued while `Attempt < MaxAttempts` (clears `StartedAt`), otherwise
Running -> Failed with "The run was interrupted N times.". Stages, usage and loop counters are kept, so a pipeline resumes at
`NextStage`. `Start` stays Queued -> Running only.

## Options considered
- Allow Start from Running: rejected, hides the crash and breaks the "one active worker" reading of the state.
- Restart the pipeline from scratch: rejected, wastes tokens already spent.
- Count attempts outside the aggregate (broker headers): rejected, the row is the source of truth (D7).

## Consequences
The consumer calls Interrupt then Start for a Running run at delivery. Two new columns plus the limits column; migration by the lead.
