# ADR 0153 - Fake Claude Code CLI for E2E

- Status: Accepted
- Date: 2026-12-08

## Context

E2E must exercise the Claude Code CLI adapter without a credential, network or cost (contract C10, A14). The api and worker
images contain no Node, and the production images must not change for tests.

## Decision

- `web/e2e/fixtures/fake-claude/` holds a Node fake (`cli.mjs`) and a bash wrapper `claude`.
- Only `docker-compose.e2e.yml` adds it: an init service copies the `node` binary of `node:22-bookworm-slim` into a volume;
  api and worker mount it and the fixtures read-only and set `Ai__ClaudeCode__ExecutablePath`.
- Scenarios are not duplicated: the fake forwards each call to the running `llm-stub` service. Every call is a new process,
  so the counters behind `pipeline-bounce1` and `pipeline-retry-pass` must live in a long-running one.
- `[stub:cc-auth]`, `[stub:cc-budget]` and `[stub:cc-slow]` are read from stdin or `--model`; the TestAiProvider prompt is
  fixed, so the model name is the only way to script it.
- The fake refuses to answer when the isolation flags or the single credential variable are wrong, so E2E fails if the
  adapter loses them.

## Options considered

- Import the stub and run it inside each CLI process: rejected, state is lost between calls (kept only as the explicit
  `FAKE_CLAUDE_STUB_URL=inprocess` for isolated checks).
- Persist the counters in files: rejected, duplicates the stub's state logic and api and worker share no writable path.
- A shell-only fake: rejected, a fork of the scenarios.
- Node installed in the images: rejected, test tooling in production.

## Consequences

The e2e stack needs `llm-stub` for the Claude Code provider too. The success and error shapes are synthesized from the
phase 1 probe (A2); they do not prove what the real CLI prints.
