# WS5a - LLM stub scenarios (agent: Codex)

Read `docs/orchestration/post-38-fixes/shared-rules.md` first (part of this brief), then `contract.md` (C12, C23) and
`web/e2e/fixtures/llm-stub/README.md`, `server.mjs`, `server.test.mjs`. Work in the worktree Orca gave you (branched from
`feat/post-38-fixes` after WS0 was integrated). ADR: 0144.

You run without anyone to ask. Do EVERY numbered item below in order; if one item cannot be done, write why in the report and
continue. A report that misses a named test is sent back.

## You OWN (exclusive)

`web/e2e/fixtures/llm-stub/**`, `docker-compose.e2e.yml` (only if a scenario needs an env var), ADR 0144,
`docs/orchestration/post-38-fixes/ws5a-report.md`.

## Work (in order)

1. **`[stub:pipeline-retry-pass]`** (C23): for a task whose text carries the marker, the FIRST Pipeline run's implementer always
   returns an edit whose `search` is not in `README` (every attempt, so the run escalates Blocked after the retries); every later
   Pipeline run for the same task returns the passing script (Modify `README` search `Hello World!`). Keep the state per task
   (key: the task id or title the prompt carries; the stage is detected by schema properties as today). Count runs, not calls:
   a new run starts with a Planner call.
2. **`[stub:analyst-late]`** (C23): the analyst response is delayed by `STUB_ANALYST_LATE_MS` (default 5000 ms) and then returns
   the normal questions script, so an E2E can move the task out of Backlog before the run's effects commit.
3. **`[stub:pipeline-whole-file]`** (C12): the implementer returns one edit of kind `replaceFile` (the camelCase value the schema
   uses; WS2 adds `ReplaceFile = 3` to `EditKind`: use the schema's exact enum string, check `docs/architecture/ai-schemas/` or the
   golden schema files on your base; if not present yet, use `replaceFile` and say so in the report) with the full new `README`
   content.
4. README of the stub: the three scenarios, the env var, the state rule.
5. **ADR 0144** "LLM stub scenarios for agent retries, late analyst and whole-file edits".

## Tests you must add (named, in `server.test.mjs`)

- `pipeline-retry-pass: first run implementer returns a search not in README on every attempt`
- `pipeline-retry-pass: second run (new planner call) returns the passing script`
- `pipeline-retry-pass: state is per task`
- `analyst-late: response delayed by STUB_ANALYST_LATE_MS`
- `pipeline-whole-file: implementer returns one replaceFile edit with full README content`
- `existing scenarios unchanged` (the 24 existing tests stay green)

## Extra commands

`node --test e2e/fixtures/llm-stub/server.test.mjs` from `web/` (the directory form fails on Windows); all green.
`docker compose -f docker-compose.yml -f docker-compose.e2e.yml config -q` if you touched the override.
