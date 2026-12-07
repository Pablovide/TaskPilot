# WS5a - LLM stub: pipeline scripts (agent: Codex)

Read `docs/orchestration/agent-pipeline/shared-rules.md` first: it is part of this brief, including section 0 (never ask, never
prompt, never push) and the report format (state your Codex version and mode). Work in the worktree Orca gave you (branched from
`feat/agent-pipeline` after WS0 was integrated). ADR: 0134 (stub part; WS5b adds the spec part). Lesson of 3.5b and 3.6: a first
pass that lacks the named tests or the ADR is sent back.

## You OWN (exclusive)

- `web/e2e/fixtures/llm-stub/**` (server, scripts, its node tests), `docker-compose.e2e.yml` (only if the stub needs new env),
  ADR 0134 (stub part), `docs/orchestration/agent-pipeline/ws5a-report.md`.

## Work (P12, C9, C24, C25)

Read the existing 3.6 stub (analyst scripts, `[stub:...]` markers, how it reads the Ollama `/api/chat` request and the JSON schema
`format`). Extend it, Node built-ins only:
- Recognise the stage from the schema SHAPE in the request's `format` (WS0 DECISION 3: Ollama `/api/chat` carries only the schema
  body, no name): a schema with property `steps` -> planner, `edits` -> implementer, `comments` -> reviewer; anything else keeps the
  3.6 analyst behaviour. Every property is required and nullable ones are `[type, "null"]` unions (WS0 DECISION 4): your responses
  must state every property (e.g. `"missingContext": null`).
- Markers in the task title (inside the task section): `[stub:pipeline-pass]`, `[stub:pipeline-bounce1]` (reviewer Bounce on its
  first call for that task, Pass after), `[stub:pipeline-loop]` (reviewer always Bounce), `[stub:pipeline-missing]` (planner
  returns MissingContext `"Which file holds the greeting text?"`), `[stub:pipeline-bad-edit]` (implementer always returns a Modify
  whose search text is not in README), `[stub:pipeline-slow]` (every pipeline response delayed by `STUB_SLOW_MS`, default 8000).
- Edits target `octocat/Hello-World` (C24): planner FilesToChange `["README", "docs/taskpilot-e2e.md"]`; implementer Modify
  `README` search `Hello World!` replace `Hello TaskPilot!`, Create `docs/taskpilot-e2e.md` with a short text; reviewer Pass with a
  rationale and one comment.
- Per-task state (bounce counters) keyed by the task key found in the task section.
- Test-only endpoint `GET /__stub/last-memory-hash?taskKey=...` (C25): first 16 hex of SHA-256 of the memory section content of the
  last request for that task, `null` when the section is empty.
- Analyst behaviour unchanged.

## Tests you must add (named, `node --test web/e2e/fixtures/llm-stub/<test file>`; note: on Node 26 run the file path, not the
directory)

`pipeline pass: planner, implementer, reviewer outputs match their schemas`, `pipeline stage is detected from the schema name`,
`pipeline bounce1: first review bounces then passes`, `pipeline loop: reviewer always bounces`, `pipeline missing: planner asks a
question`, `pipeline bad-edit: implementer search text not in README`, `pipeline slow: responses delayed`,
`memory hash endpoint returns the hash of the last memory section`, `memory hash is null without memory`, `analyst scripts
unchanged` (the 3.6 tests still pass), `unknown marker falls back to pass`.
Also: `docker compose -f docker-compose.yml -f docker-compose.e2e.yml config` valid.
