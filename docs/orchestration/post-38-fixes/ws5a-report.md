# WS5a report - LLM stub scenarios

## Summary

Added deterministic E2E stub scenarios for a pipeline that fails its first run then passes on a fresh run, a delayed analyst
response, and a whole-file edit. Added ADR 0144 and documented markers, timing configuration, per-task state and reset behavior.

## Files

- `web/e2e/fixtures/llm-stub/server.mjs`
- `web/e2e/fixtures/llm-stub/server.test.mjs`
- `web/e2e/fixtures/llm-stub/README.md`
- `docs/adr/0144-llm-stub-scenarios-for-agent-retries-late-analyst-and-whole-file-edits.md`
- `docs/orchestration/post-38-fixes/ws5a-report.md`

## Decisions implemented (F/C ids)

- C23: pipeline run boundary is a Planner call; the first marked run gives every Implementer attempt a README search that never
  matches, while subsequent runs use the passing edits. State is keyed per task key, falling back to title when no key exists.
- C23: analyst-late reads `STUB_ANALYST_LATE_MS`, default 5000 ms, and then returns the normal ready/questions output.
- C12/C23: whole-file scenario emits exactly one `replaceFile` edit with complete README contents, using the camelCase schema
  enum spelling specified in the brief.
- `/__stub/reset` clears the new per-task pipeline state along with existing scenario, bounce and memory state.

## Reproduction and root cause

F6 reproduction from `lead-repro-f6.md` showed analyst effects committing after a task left Backlog while a model call was in
flight. The analyst-late stub scenario gives an E2E a deterministic window to exercise this race; the application fix belongs to
WS1.

F8 reproduction from `lead-repro-f8.md` showed invalid Implementer searches repeatedly failing validation and escalating the
pipeline as Blocked, without a recorded Implementer stage. The first-run retry-pass behavior reproduces this failure path and
allows a later retry to pass; application changes belong to WS2 and other owners.

## Tests added (each one named)

- `pipeline-retry-pass: first run implementer returns a search not in README on every attempt`
- `pipeline-retry-pass: second run (new planner call) returns the passing script`
- `pipeline-retry-pass: state is per task`
- `analyst-late: response delayed by STUB_ANALYST_LATE_MS`
- `pipeline-whole-file: implementer returns one replaceFile edit with full README content`
- `existing scenarios unchanged`

## ADRs written or superseded

- ADR 0144, `LLM stub scenarios for agent retries, late analyst and whole-file edits` (Accepted).
- Index row for `docs/adr/README.md`: `0144 LLM stub scenarios for agent retries, late analyst and whole-file edits (Accepted)`.

## Verification

| Command | Result |
|---|---|
| `node --test e2e/fixtures/llm-stub/server.test.mjs` (from `web/`) | Passed: 30 tests, including all 24 pre-existing tests; 0 failures. |
| `git diff --check` | Passed. |
| `docker compose -f docker-compose.yml -f docker-compose.e2e.yml config -q` | Not run; `docker-compose.e2e.yml` was not changed. |
| Codex version and mode | GPT-6, Default mode; exact app build version was not exposed in the session. |

## DECISION items

- When a prompt has no parseable task key, use its task title as the pipeline state key; rejected a shared scenario counter because
  it would make E2E outcomes depend on test ordering.
- Test task IDs use the existing `PREFIX-digits` prompt format. Initial test IDs with a word suffix were not parsed as task keys
  and therefore correctly fell back to identical titles; the tests were corrected to valid task IDs.
- Use a concise complete fixture README (`# TaskPilot`, greeting, and fixture note) as the `replaceFile` content; no canonical
  full README content is specified by the stub contract.

## Requests for changes outside owned files

None from the WS0 report are addressed to WS5a. `docs/adr/README.md` is lead-only; the ADR index row is listed above for lead
integration.
