# WS5a report - LLM stub + E2E Compose override

## Summary

Added a deterministic, test-only Ollama-compatible HTTP stub and an isolated Compose override for analyst E2E. The stub supports
the adapter's non-streaming `/api/chat` and `/api/tags` paths, test call counters, reset, deterministic scenarios, stable usage,
and disconnect-aware slow responses. Codex version: 0.161.0; mode: dispatched Orca worker, approval `never`,
`danger-full-access`.

## Files

- `web/e2e/fixtures/llm-stub/server.mjs`
- `web/e2e/fixtures/llm-stub/server.test.mjs`
- `web/e2e/fixtures/llm-stub/README.md`
- `docker-compose.e2e.yml`
- `docs/adr/0122-deterministic-ollama-stub-for-analyst-e2e.md`
- `docs/orchestration/analyst-agent/ws5a-report.md`

## Decisions implemented (R/C ids)

- R12: deterministic marker-selected test responses and Node built-in tests; the response follows the Ollama chat envelope observed
  in `MeaiLlmClient` and `OllamaWireTests`.
- C19: new separate `docker-compose.e2e.yml`, Node 22 Alpine, read-only stub mount, internal port 11434, `/api/tags` healthcheck,
  no published host port.

## Tests added (each one named)

- `TagsListsModel`
- `ChatAsk2FirstCallReturnsTwoQuestions`
- `ChatAsk2WithAnswersReturnsReady`
- `ChatReadyReturnsScore5`
- `ChatGarbageReturnsInvalidJson`
- `ChatSlowIsAbortable`
- `ChatAsk1ReturnsNewQuestionEachRound`
- `ChatWithoutMarkerReturnsReady3`
- `UsageFieldsPresent`
- `UnknownPathIs404`
- `CallsCounterAndReset`

## Verification

| Command | Result |
|---|---|
| `node --test web/e2e/fixtures/llm-stub/server.test.mjs` | PASS: 11 tests, 0 failures |
| `node --test web/e2e/fixtures/llm-stub/` | FAILED: installed Node 26.0.0 treats the directory argument as a module path and reports `MODULE_NOT_FOUND`; the explicit test-file invocation passes |
| `docker compose -f docker-compose.yml -f docker-compose.e2e.yml config` | PASS: valid config; Compose warned that the local `.env` values used by the base stack are unset |
| `docker compose -p taskpilot -f docker-compose.yml -f docker-compose.e2e.yml up -d --wait llm-stub` | PASS: only `taskpilot-llm-stub-1` started and reached Healthy |
| `docker compose -p taskpilot -f docker-compose.yml -f docker-compose.e2e.yml stop llm-stub` | PASS: only `taskpilot-llm-stub-1` stopped |
| `git diff --check` | PASS |

## DECISION items

- `ask2` recognizes answered questions in the `Previous rounds` portion of request messages from two `Answer:` lines; a fallback
  recognizes the payment provider/currency question phrasing with corresponding answer text. This handles the prompt's round data
  without relying on prompt wording outside that section. Rejected: count answers in any message section, which could mistake
  unrelated task/comment text for submitted answers.
- `maxrounds` uses the same always-not-ready, round-numbered response path as `ask1`; the caller reaches its configured maximum
  through repeated prompt rounds. Rejected: add a separate artificial threshold that could drift from the configured limit.
- The exact directory-form Node command cannot run on the installed Node 26.0.0; validated the same test suite via the explicit
  `server.test.mjs` path. Rejected: add an npm script or package solely to work around Node's directory argument handling.

## Requests for changes outside owned files

- None.
