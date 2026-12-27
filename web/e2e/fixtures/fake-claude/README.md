# Fake Claude Code CLI

Test-only replacement of `claude` for the e2e stack (ADR 0153). Node built-ins only. `claude` is the bash wrapper the api and
worker run (`Ai__ClaudeCode__ExecutablePath=/opt/fake-claude/claude`); `cli.mjs` is the fake.

- Accepts the flags of contract C3. Any other flag or a positional argument exits 1 (`error: unknown option`).
- Exits 2 without answering when `--tools` is not `""`, `--disallowedTools` is not `mcp__*`, `--strict-mcp-config` is
  missing, zero or two credential variables are set, or `--bare` comes with `CLAUDE_CODE_OAUTH_TOKEN`.
- `--version` prints `2.1.339 (Claude Code)`.
- Prints one JSON object in the A2 shape. Exit 1 when `is_error` is true.

Scenarios are those of `../llm-stub` (see its README), including architect and tester detection by schema property and the four
Full pipeline scenarios. Retry scripts derive their answers from prompt feedback and diff sections, so they survive a Worker
restart. The fake posts stdin, system prompt and `--json-schema` to
`http://llm-stub:11434/api/chat`, so counters (`/__stub/calls`, `/__stub/reset`) cover both. The connection probe (`ok`
schema) is answered locally.

| Marker (stdin or `--model`) | Answer |
| --- | --- |
| `[stub:cc-auth]` | exit 1, `api_error` `authentication_failed` |
| `[stub:cc-budget]` | exit 1, `subtype` `error_max_budget_usd`, cost = `--max-budget-usd` (default 0.01) |
| `[stub:cc-slow]` | waits 30 s, then the normal answer; stops on SIGINT / SIGTERM |

`FAKE_CLAUDE_STUB_URL` overrides the stub address; `inprocess` runs a private stub (no state between calls). The adapter
starts the CLI with an empty environment, so in the stack the default is always used.

Tests: `node --test web/e2e/fixtures/fake-claude/cli.test.mjs`.
