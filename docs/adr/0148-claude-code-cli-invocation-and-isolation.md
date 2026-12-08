# ADR 0148 - Claude Code CLI invocation and isolation

- Status: Accepted
- Date: 2026-12-08

## Context

The CLI is an agent. TaskPilot uses it only as a model gateway (contract C3), with a real credential and untrusted text.

## Decision

- One process per `CompleteAsync` call, through `IProcessRunner` (ADR 0146).
- Arguments (a list, no shell): `-p --output-format json --json-schema <schema> --model <model> --system-prompt <prompt>
  --tools "" --disallowedTools "mcp__*" --strict-mcp-config --permission-mode dontAsk --no-session-persistence
  --max-turns <n> --setting-sources ""`, then `--max-budget-usd` when `MaxUsdPerCall` is set and `--bare` only for an API
  key (bare mode does not read the OAuth token).
- Environment: empty, then `PATH`, `HOME`, `CLAUDE_CONFIG_DIR`, `DISABLE_AUTOUPDATER=1`,
  `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1` (names from the env-vars documentation), one of `CLAUDE_CODE_OAUTH_TOKEN`
  or `ANTHROPIC_API_KEY`, and the host's proxy variables when present.
- Per call, three directories under `Ai__ClaudeCode__WorkRoot` (mode 0700): HOME, config, and an empty working directory.
  They are deleted after the call, whatever its outcome.
- Stdin: `<<<USER>>>` or `<<<ASSISTANT>>>` on its own line, the content verbatim, a blank line after each message, and a
  final line `Answer with the JSON object only.` Over 9 MB is `Llm.ContextTooLarge` before the process starts; so is a
  system prompt of 128 KiB or more, the Linux limit of one argument.
- One semaphore per host (`MaxConcurrency`). The wait for it is not part of the request timeout.
- Cancellation: SIGINT, SIGTERM after 5 s, then kill of the tree (Linux); elsewhere the tree is killed at once. Timeout
  and output over the cap kill the tree at once.
- `MaxOutputTokens` and `Temperature` have no flag and are not enforced by the CLI.
- The factory caches one client per (kind, model, credential kind, SHA-256 of the protected credential, `MaxUsdPerCall`).

### Amendment (review 1, R1-01)

The CLI expands `@<path>` mentions it finds in stdin and sends the file to the provider, even with `--tools ""` and outside
`--bare` (reproduced on Linux with CLI 2.1.339 in the worker image: a canary file named in stdin reached a fake `/v1/messages`
endpoint with an OAuth token). Task text, comments, memory and repository files are untrusted, so the adapter also sets
`CLAUDE_CODE_DISABLE_ATTACHMENTS=1` and passes `--settings {"permissions":{"deny":["Read(//**)","Read(~/**)"]}}` (each alone
stopped the leak; both are kept, defence in depth). The fake CLI of the E2E refuses a call without them. Re-run the canary probe
(`docs/orchestration/claude-code-provider/status.md`, R1-01) on every CLI upgrade.

## Options considered

- The prompt as an argument: rejected, visible in process lists and limited in length.
- Inheriting the host environment and removing secrets: rejected, a new secret would leak by default.
- One long-lived CLI session: rejected, state would cross tasks.

## Consequences

`--max-turns` is hidden from `--help` and the minimum that works is not measured (no credential). A CLI upgrade needs the
flags checked again.
