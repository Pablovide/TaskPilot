# ADR 0150 - Admin backend for the Claude Code CLI provider

- Status: Accepted
- Date: 2026-12-08

## Context

ADR 0145 defines the configuration; ADR 0099 defines the admin operations and the write-only key that is kept when
omitted. With `ClaudeCodeCli` a kept key can belong to another provider, and a successful test can name the CLI version
(contract C2, C6, A4, A5, A12).

## Decision

- `credentialKind` and `maxUsdPerCall` pass to the domain; the credential is protected with `ISecretProtector` first.
- An omitted credential is kept for `ClaudeCodeCli` only when the stored configuration is already `ClaudeCodeCli` and
  `credentialKind` does not change. Otherwise the answer is `Agents.ApiKeyRequired`. Other kinds keep it as before.
- Any endpoint text on `ClaudeCodeCli`, parsable or not, is `Agents.EndpointNotAllowed`.
- `TestAiProvider` maps the three new `Llm` errors to their fixed messages. On success, when `IAiProviderRuntimeInfo`
  describes the kind, `message` is `Connection OK (<description>).`; otherwise it is omitted, as for Ollama.
- The description is not part of `latencyMs`; if the 60 s cap fires while reading it, the test still succeeds without it.
- The runtime info dependency is optional, so a host that registers none still tests the provider.

## Options considered

- Keep any stored key on a switch to the CLI: rejected, another provider's key would be sent to Anthropic.
- Keep the key when the credential kind changes: rejected, an API key would be passed as an OAuth token or the reverse.
- A separate `runtime` response field: rejected, contract C6 puts the version in the message.

## Consequences

After switching away from the CLI and back, the administrator enters the credential again. `message` can now be present
when `ok` is true, which the OpenAPI description and enum of `AiProviderTestResult` must allow.
