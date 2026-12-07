# WS5a report - LLM stub pipeline

## Summary

Extended the deterministic Ollama stub with schema-shape pipeline routing, per-task reviewer state, configurable slow responses,
and the test-only memory hash endpoint. Preserved the analyst response path. Codex CLI 0.161.0, Default mode.

## Files

- `web/e2e/fixtures/llm-stub/server.mjs`
- `web/e2e/fixtures/llm-stub/server.test.mjs`
- `web/e2e/fixtures/llm-stub/README.md`
- `docs/adr/0134-deterministic-ollama-stub-for-agent-pipeline.md`
- `docs/orchestration/agent-pipeline/ws5a-report.md`

## Decisions implemented (P/C ids)

- P12: Pipeline responses selected by JSON schema properties; analyst responses remain the fallback.
- C9: Pipeline responses state every top-level property, including nullable fields.
- C24: The edits target `octocat/Hello-World` paths `README` and `docs/taskpilot-e2e.md`.
- C25: The test endpoint hashes the latest task memory content to 16 SHA-256 hex characters and returns null for empty memory.

## Tests added (each one named)

- `pipeline pass: planner, implementer, reviewer outputs match their schemas`
- `pipeline stage is detected from the schema name`
- `pipeline bounce1: first review bounces then passes`
- `pipeline loop: reviewer always bounces`
- `pipeline missing: planner asks a question`
- `pipeline bad-edit: implementer search text not in README`
- `pipeline slow: responses delayed`
- `memory hash endpoint returns the hash of the last memory section`
- `memory hash is null without memory`
- `analyst scripts unchanged`
- `unknown marker falls back to pass`

## ADRs written

- ADR 0134 - Deterministic Ollama stub for agent pipeline (Accepted; stub decision portion).

## Verification

| Command | Result |
|---|---|
| `node --test web/e2e/fixtures/llm-stub/server.test.mjs` | PASS, 23 tests |
| `docker compose -f docker-compose.yml -f docker-compose.e2e.yml config` | PASS; Compose emitted unset environment-variable warnings |
| `src/: dotnet build TaskPilot.slnx -c Release` | PASS, 0 warnings, 0 errors (after an initial concurrent build collision) |
| `src/: dotnet format TaskPilot.slnx --verify-no-changes` | PASS |
| `src/: dotnet test TaskPilot.slnx -c Release` | PASS, 760 Api tests passed, 14 live tests skipped |
| `web/: npm ci` | PASS; existing lockfile install, no manifest changes |
| `web/: npm run lint` | PASS |
| `web/: npm run typecheck` | PASS |
| `web/: npm run build` | PASS |
| Raw colour / arbitrary-value grep on touched web source files | PASS, not applicable; no `web/src` files touched |
| `git diff --check` | PASS |

## DECISION items

- The memory endpoint trims surrounding whitespace from the delimited section before hashing; a whitespace-only section therefore
  returns null. This treats prompt-formatting whitespace as an empty memory value. Hashing wrapper newlines was rejected because
  the endpoint is intended to identify the memory content, not the section formatting.
- Reviewer bounce state is keyed by the task key and counts reviewer calls only; planner and implementer retries do not consume a
  bounce attempt.

## Requests for changes outside owned files

- None.
