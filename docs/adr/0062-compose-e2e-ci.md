# ADR 0062 - Compose end-to-end CI job

- Status: Accepted
- Date: 2026-10-27

## Context

Unit and build checks do not verify the walking skeleton across the web, API, database, and broker containers.

## Decision

CI uses the development environment template to start the Compose stack, waits for health, runs the Playwright smoke suite against `http://localhost:3000`, uploads its report when the job fails, and always tears the stack and volumes down.

## Options considered

- Rely only on individual service build jobs: rejected because they cannot catch integration failures across the stack.
- Leave containers running after the job: rejected because CI runners should release services and data after each run.

## Consequences

The integration job exercises the same stack developers run locally. It requires a Docker-enabled CI runner and the `web/e2e` tests owned by WS6.
