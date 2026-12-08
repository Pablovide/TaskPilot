# AI provider: Claude Code CLI

Provider kind `ClaudeCodeCli` (ADR 0145) runs the Claude Code CLI headless as a child process of the Api (TestAiProvider)
and the Worker (agent runs). The CLI is a text-in / JSON-out model gateway: no tools, no MCP, no sessions.

## Flow

One `ILlmClient.CompleteAsync<T>` call is one CLI process and one provider attempt; retries stay in
`StructuredCallHelper`. The process is run only through `IProcessRunner` (ADR 0146).

## Invocation

- Flags: `-p`, `--output-format json`, `--json-schema`, `--model`, `--system-prompt`, `--tools ""`,
  `--disallowedTools "mcp__*"`, `--strict-mcp-config`, `--permission-mode dontAsk`, `--no-session-persistence`,
  `--max-turns`, `--setting-sources ""`, `--settings` denying every `Read` (ADR 0148 amendment), `--max-budget-usd` when `MaxUsdPerCall` is set, `--bare` only for an API key.
- The conversation goes to stdin, never into an argument: `<<<USER>>>` / `<<<ASSISTANT>>>` blocks and a closing line.
- Environment: `PATH`, `HOME`, `CLAUDE_CONFIG_DIR`, `DISABLE_AUTOUPDATER`, `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC`, `CLAUDE_CODE_DISABLE_ATTACHMENTS` (no `@path` expansion, ADR 0148 amendment), the
  one credential variable and the host's proxy variables if any. HOME, config and working directory are per call and
  deleted afterwards.
- A cancelled call gets SIGINT, then SIGTERM, then a kill of the process tree (ADR 0148).
- Pinned CLI version: 2.1.339.

## Security model

- No tools and no MCP server; the working directory is an empty per-call temporary directory.
- The environment starts empty. It holds only what the CLI needs and exactly one credential variable
  (`CLAUDE_CODE_OAUTH_TOKEN` or `ANTHROPIC_API_KEY`).
- The credential is stored encrypted (ADR 0022) and never appears in arguments, logs, exceptions or responses.
- Task text, comments and repository context are sent to Anthropic when this provider is active.

- File mentions: the CLI would expand `@<path>` in stdin and send the file even without tools; `CLAUDE_CODE_DISABLE_ATTACHMENTS=1` and
  `--settings` denying every `Read` stop it (verified with a canary on Linux, review 1 R1-01).
- A stored credential that cannot be decrypted is logged as a warning with the secrets error code only and fails the call as
  `Llm.AuthenticationFailed` (review 1 R1-04).

## Output and error mapping

The CLI prints one JSON object. Failure is read from `is_error`, `api_error` and the exit code, never from `subtype`.
`structured_output` (else the `result` text) goes through the same strict parser and schema validator as Ollama.
Provider-specific failures: `Llm.AuthenticationFailed`, `Llm.ProviderNotInstalled`, `Llm.BudgetExceeded`.
Cache tokens count as input. The full table is in ADR 0149.

## Cost

`total_cost_usd` is stored as the run's reported cost and preferred over `ILlmPricing` (ADR 0147). It is an estimate, and
for a subscription token it is not an invoice.

## Limits and differences from Ollama

- No temperature and no maximum output flag: neither is enforced by the CLI. The run's token budget still applies.
- Input over 9 MB, or a system prompt of 128 KiB or more, is refused as `Llm.ContextTooLarge` before the process starts.
- Defaults: 3 turns, 600 s timeout, 2 concurrent processes, 4 MB of output.

## Operations

Settings live under `Ai__ClaudeCode__*` (`ExecutablePath`, `WorkRoot`, `MaxTurns`, `RequestTimeoutSeconds`,
`MaxConcurrency`, `MaxOutputBytes`). The provider and its credential are configured in Admin, never seeded.
