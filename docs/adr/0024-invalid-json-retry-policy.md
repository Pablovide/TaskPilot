# ADR 0024 - Invalid JSON retry policy

- Status: Accepted
- Date: 2026-10-20

## Context
Structured model output can be malformed or fail contract validation.

## Decision
Retry invalid output at most twice, appending the validation error to each retry prompt; after the third invalid response, block the stage.

## Options considered
- Retry indefinitely: rejected because it has no bounded cost or termination.
- Fail the run immediately: rejected because two repair attempts are inexpensive recovery opportunities.

## Consequences
The stage layer maps exhausted retries to `StageOutcome.Blocked`, and the aggregate escalates as `Blocked`.
