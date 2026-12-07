# Deterministic Ollama stub

This test-only Node HTTP server implements the Ollama subset used by `MeaiLlmClient`: non-streaming `POST /api/chat`, plus
`GET /api/tags` for the configured model. It uses only Node built-ins and listens on port 11434. Chat output is selected from
`[stub:ask2]`, `[stub:ready]`, `[stub:garbage]`, `[stub:slow]`, `[stub:ask1]`, or `[stub:maxrounds]` in request messages.
Pipeline requests are detected from the properties in Ollama's schema body (`steps`, `edits`, or `comments`) and use task-title
markers `[stub:pipeline-pass]`, `[stub:pipeline-bounce1]`, `[stub:pipeline-loop]`, `[stub:pipeline-missing]`,
`[stub:pipeline-bad-edit]`, and `[stub:pipeline-slow]`. The pipeline slow delay is `STUB_SLOW_MS` (default 8000).

`GET /__stub/calls` returns per-scenario counts, `GET /__stub/last-memory-hash?taskKey=...` returns the last memory section hash,
and `POST /__stub/reset` clears state. The server logs only one scenario/status line per chat call, never prompt contents.
`LLM_STUB_MODEL` overrides the model name (default `qwen2.5:0.5b`). Run tests with
`node --test web/e2e/fixtures/llm-stub/server.test.mjs`.
