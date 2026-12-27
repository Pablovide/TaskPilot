# WS3 report - Stubs and compose override

## Summary

Added schema-property stage detection and deterministic Full pipeline scripts to the Ollama stub used by both the HTTP E2E path and the fake Claude CLI. Added the Full E2E compose override; no stack was started.

## Files

- `web/e2e/fixtures/llm-stub/server.mjs`, `server.test.mjs`, `README.md`
- `web/e2e/fixtures/fake-claude/cli.test.mjs`, `README.md`
- `docker-compose.e2e-full.yml`
- `docs/orchestration/full-pipeline/ws3-report.md`

## Decisions implemented

- F8 stub requirements and C12: `designNotes` selects architect and `testSummary` selects tester before reviewer detection; the four Full scenarios are implemented.
- F8 compose requirement: the override sets only `Agents__Pipeline__Profile: Full` on api and worker.

## Tests added

- llm-stub `pipeline pass: planner, architect, implementer, reviewer, tester outputs match their schemas`
- llm-stub `pipeline stage is detected from the schema name`
- llm-stub `pipeline-full-design changes design and edit after the review bounce`
- llm-stub `pipeline-full-test-bounce reworks, reviews, and passes the next tester call`
- llm-stub `pipeline-full-test-loop always bounces`
- fake Claude `pipeline full stage detection returns architect and tester shapes before reviewer matching`
- fake Claude `pipeline-full-design derives the second architect and implementer answers from feedback sections`
- fake Claude `pipeline-full-test-bounce reworks then passes reviewer and tester`
- fake Claude `pipeline-full-test-loop always bounces`

## ADRs

No ADR added or changed. Read ADR 0144 and ADR 0153.

## Verification

| Command | Result |
|---|---|
| `node --test web/e2e/fixtures/llm-stub/server.test.mjs` | 33 passed, 0 failed |
| `node --test web/e2e/fixtures/fake-claude/cli.test.mjs` | 22 passed, 0 failed |
| `npm ci` in `web/` | completed; npm reported 9 dependency audit findings and a Node engine mismatch (repo requests Node 24, environment has Node 26) |
| `npm run lint` in `web/` | exit 0 |
| `npm run typecheck` in `web/` | exit 0 |
| `docker compose -f docker-compose.yml -f docker-compose.e2e.yml -f docker-compose.e2e-full.yml config` with `POSTGRES_PASSWORD=x` | exit 0; compose emitted warnings for other unset environment variables; api and worker resolved to Full |

Not run: .NET build, format, and test commands because this workstream owns only stub fixtures and the compose override; no Docker services or E2E scenarios were started.

## DECISION items

1. Full design feedback is detected from `review-feedback` and `previous-design`; the design script changes when `previous-design` exists, while the implementer changes the README replacement when either review or tester feedback is present.
2. The test bounce is prompt-only: the first tester call sees no reworked phrase in the prompt diff and bounces; the implementer changes the replacement text, the reviewer passes with `test-feedback`, and the next tester passes by seeing the reworked phrase in `diff`. The test-loop marker always bounces.
3. Full scenarios use the same README `modify` edit as existing scenarios, preserving a public repository path and valid search text.

## Requests outside owned files

None.
