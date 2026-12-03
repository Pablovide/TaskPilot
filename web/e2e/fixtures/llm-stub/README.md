# Deterministic Ollama stub

This test-only Node HTTP server implements the Ollama subset used by `MeaiLlmClient`: non-streaming `POST /api/chat`, plus
`GET /api/tags` for the configured model. It uses only Node built-ins and listens on port 11434. Chat output is selected from
`[stub:ask2]`, `[stub:ready]`, `[stub:garbage]`, `[stub:slow]`, `[stub:ask1]`, or `[stub:maxrounds]` in request messages.

`GET /__stub/calls` returns per-scenario counts and `POST /__stub/reset` clears them. The server logs only one scenario/status
line per chat call, never prompt contents. `LLM_STUB_MODEL` overrides the model name (default `qwen2.5:0.5b`). Run tests with
`node --test web/e2e/fixtures/llm-stub/`.
