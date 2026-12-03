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

The API and browser scenarios are implemented in `web/e2e/api-analyst.spec.ts`, `web/e2e/analyst-ui.spec.ts`, and the opt-in
`web/e2e/analyst-live.spec.ts`. They configure the Ollama provider through the admin API and restore its prior value when one
was present. The live smoke is gated by `E2E_ANALYST_LIVE=1` and writes observations to `test-results/analyst-live.json`; model
verdicts are recorded rather than judged. The normal deterministic tests use the compose stub, while the live smoke targets the
configured real Ollama endpoint.
