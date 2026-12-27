# Deterministic Ollama stub

This test-only Node HTTP server implements the Ollama subset used by `MeaiLlmClient`: non-streaming `POST /api/chat`, plus
`GET /api/tags` for the configured model. It uses only Node built-ins and listens on port 11434. Chat output is selected from
`[stub:ask2]`, `[stub:ready]`, `[stub:garbage]`, `[stub:slow]`, `[stub:ask1]`, or `[stub:maxrounds]` in request messages.
Pipeline requests are detected from the properties in Ollama's schema body (`steps`, `designNotes`, `edits`, `testSummary`, or `comments`) and use task-title
markers `[stub:pipeline-pass]`, `[stub:pipeline-bounce1]`, `[stub:pipeline-loop]`, `[stub:pipeline-missing]`,
`[stub:pipeline-bad-edit]`, `[stub:pipeline-slow]`, `[stub:pipeline-retry-pass]`, `[stub:pipeline-whole-file]`,
`[stub:pipeline-full-pass]`, `[stub:pipeline-full-design]`, `[stub:pipeline-full-test-bounce]`, and
`[stub:pipeline-full-test-loop]`. The Full design and test scenarios read their feedback sections and changed diff from each prompt,
so their retry behavior survives a Worker restart. The
pipeline slow delay is `STUB_SLOW_MS` (default 8000). The retry-pass scenario returns a README search that never matches on
every implementer attempt in the first run; the first Planner call starts a run, and a later Planner call starts the passing run.
Its run counter is isolated by task key (or title if no key is present), and `/__stub/reset` clears it.

The delivery scenarios need `docker-compose.e2e-delivery.yml`: `[stub:pipeline-delivery]` changes the greeting that the `files`
section shows, so a second run on the same branch has something to change; `[stub:pipeline-hostile]` plans with mentions, quick
actions, closing keywords and HTML; `[stub:pipeline-ci-file]` always edits a workflow file.

`[stub:analyst-late]` returns the normal ready/questions script after `STUB_ANALYST_LATE_MS` (default 5000 ms), allowing an
E2E to move the task while the analyst call is in flight. `[stub:pipeline-whole-file]` returns a single `replaceFile` edit
with the complete new README content.

`GET /__stub/calls` returns per-scenario counts, `GET /__stub/last-memory-hash?taskKey=...` returns the last memory section hash,
and `POST /__stub/reset` clears scenario counts, memory hashes, reviewer bounce counts, and per-task pipeline run state. The
server logs only one scenario/status line per chat call, never prompt contents.
`LLM_STUB_MODEL` overrides the model name (default `qwen2.5:0.5b`). Run tests with
`node --test web/e2e/fixtures/llm-stub/server.test.mjs`.
