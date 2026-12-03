# ADR 0122 - Deterministic Ollama stub for analyst E2E

- Status: Accepted
- Date: 2026-12-03
- Implements: R12, C19 of task 3.6 (`docs/orchestration/analyst-agent/contract.md`)
- Relates to: [0098](0098-ollama-provider.md), [0100](0100-ollama-compose-runtime.md), [0102](0102-ai-provider-e2e-strategy.md)

## Context

The analyst E2E needs predictable structured output, retries and cancellation without downloading or invoking a real model. The
Ollama adapter uses non-streaming `POST /api/chat`; E2E needs a test-only provider with the same response shape and the existing
Compose stack must stay independent of model services by default.

## Decision

- `web/e2e/fixtures/llm-stub/server.mjs` is a Node built-ins-only test server. It implements `POST /api/chat`, `GET /api/tags`,
  and test control endpoints `GET /__stub/calls` and `POST /__stub/reset`; unsupported paths return JSON 404. Chat responses use
  Ollama's `message.content`, `model`, `done`, `prompt_eval_count`, and `eval_count` fields.
- The marker in request messages selects deterministic `ask2`, `ready`, `garbage`, `slow`, `ask1`, and `maxrounds` responses.
  The slow response waits 20 seconds and its timer is cancelled when the client disconnects. Usage is deterministic and prompt
  text is never logged.
- `docker-compose.e2e.yml` adds a `node:22-alpine` service on the Compose network with the fixture mounted read-only. It exposes
  container port 11434 without publishing a host port and checks `/api/tags` for health.
- Stub tests use Node's built-in test runner and no npm dependency. The service is started and stopped independently from the
  rest of the Compose stack.

## Options considered

- Use a real local Ollama model: rejected because inference time and output can vary and model availability would become an E2E
  prerequisite.
- Add a third-party mock server package: rejected because the required Ollama subset is small and Node built-ins suffice.
- Publish port 11434 on the host: rejected because the API and Worker reach the stub through the Compose network.

## Consequences

Analyst API and UI E2E can exercise retry, question, ready and cancellation cases without model downloads. The stub implements
only the subset used by this adapter and is not a general Ollama replacement.

## Analyst E2E coverage (WS5b)

- **Specs.** `web/e2e/api-analyst.spec.ts` (API, R12 and the C11 pre-check order), `web/e2e/analyst-ui.spec.ts` (R11 UI and the
  screenshots in `docs/orchestration/analyst-agent/screens/`) and the opt-in `web/e2e/analyst-live.spec.ts`. Each deterministic
  spec PUTs the stub as the provider (`Ollama`, `http://llm-stub:11434`, `stub-model`, budget 20000) in `beforeAll` and restores
  the previous configuration in `afterAll` when one existed. Helpers are appended to `web/e2e/support.ts`.
- **Scenario selection.** The stub marker lives in the task title, so it reaches the prompt through the task section (data, never
  instructions); usage is asserted exactly (110 in + 50 out per first-round call).
- **Stub counters and the Worker restart.** The stub port stays unpublished (above). The specs read `/__stub/calls` inside the stub
  container with `docker exec` and restart the Worker with `docker restart`; container names default to the compose project
  `taskpilot` (`E2E_STUB_CONTAINER`, `E2E_WORKER_CONTAINER` override them). Without the Docker CLI the count assertion is
  skipped with an annotation and the restart test skips with the reason. The restart test relies on the sweep thresholds of
  `docker-compose.e2e.yml` (interval 5 s, heartbeat timeout 20 s) and expects the run to finish with `attempt: 2`.
- **Provider not configured.** There is no operation that removes the singleton provider, so the C11 "provider configured" case
  is observed only when no provider exists before the API spec runs (fresh volumes, spec run first) and skips otherwise.
- **Known defects as expected failures.** Tests blocked by a defect outside the spec files keep their strict assertions and are
  marked `test.fail(...)` with the reason, so the suite stays green and the marker must come off when the defect is fixed
  (Playwright then reports "expected to fail but passed"). The max-rounds screenshot is taken with the round list served through
  `page.route` while the real path is blocked; the API test keeps the real path.
- **Live smoke.** `E2E_ANALYST_LIVE=1` with profile `ai` and `${OLLAMA_MODEL}`: three tasks (vague, medium, clear), one queue each,
  ten minutes per run, observations (outcome, questions, score, tokens, latency, attempts) written to
  `web/test-results/analyst-live.json`. Model verdicts are recorded, never asserted; only infrastructure errors fail it.
