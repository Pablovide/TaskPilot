# ADR 0152 - Admin form for ClaudeCodeCli

- Status: Accepted
- Date: 2026-12-08
- Implements: C7, A4, A5 of `docs/orchestration/claude-code-provider/contract.md`
- Relates to: [0101](0101-admin-ai-provider-tab.md), [0145](0145-claude-code-cli-provider-kind-and-configuration.md)

## Context

The admin "AI provider" tab knows Ollama and a disabled Commercial kind. `ClaudeCodeCli` needs a credential of one of two
types, an optional money cap and no endpoint.

## Decision

- Kinds: Ollama, "Claude Code (CLI)", "Commercial API" (disabled).
- For Claude Code: free-text model with `sonnet` / `opus` / `haiku` suggestions, a credential type radio group (subscription
  token by default), one write-only "Credential" field, optional "Max USD per call", max tokens; no endpoint. Help text says
  how to get each credential and that task text, comments and repository context are sent to Anthropic.
- The credential counts as stored only when it was saved for `ClaudeCodeCli` with the selected type; otherwise the form
  requires one. A typed credential is cleared when the kind or type changes.
- "Max USD per call" is a text input with a decimal keypad: a number input reports unreadable text as empty, which would
  save no cap without saying so. It is sent only for `ClaudeCodeCli`, so saving another kind clears it.
- The test result shows the server `message` on success too (CLI version).
- The form to request mapping is a pure module (`web/src/lib/api/aiProvider.ts`) covered by `e2e/logic.spec.ts`.

## Options considered

- Two credential fields, one per type: rejected, the contract has one write-only field.
- Trust `hasApiKey` after a change of kind or type: rejected, the CLI would get the secret under the wrong variable.

## Consequences

An administrator who switches back to Claude Code from Ollama types the credential again.
