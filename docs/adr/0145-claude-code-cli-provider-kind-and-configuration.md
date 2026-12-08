# ADR 0145 - Claude Code CLI provider kind and its configuration

- Status: Accepted
- Date: 2026-12-08

## Context

Commercial models are reached by running the Claude Code CLI headless as a child process (contract C1, C2, A4). The
installation-wide `AiProviderConfig` (ADR 0008) has to describe it without changing the Ollama behaviour.

## Decision

- `ProviderKind.ClaudeCodeCli = 2` is appended; existing numbers do not change. `Commercial` stays unimplemented.
- `CredentialKind { ApiKey = 0, OAuthToken = 1 }` says what the write-only `apiKey` field holds. It is required for
  `ClaudeCodeCli` (`Agents.CredentialKindRequired`) and stored null for every other kind.
- `ClaudeCodeCli` needs a credential (`Agents.ApiKeyRequired`) and refuses an endpoint (`Agents.EndpointNotAllowed`).
- `MaxUsdPerCall` is optional and stored for any kind; only the CLI uses it. A value that is not greater than zero once
  rounded to 6 decimals, or that overflows `decimal(18,6)`, is `Agents.MaxUsdInvalid`.
- The model is limited to 200 characters for every kind (`Agents.ModelInvalid`).
- New `Llm.AuthenticationFailed`, `Llm.ProviderNotInstalled` and `Llm.BudgetExceeded`, each with a fixed TestAiProvider
  message.
- `IAiProviderRuntimeInfo` lets the admin test report the CLI version without the domain knowing about processes.

## Options considered

- Ignore an endpoint on the CLI kind: rejected, the administrator would believe it is used.
- Guess the credential kind from the token prefix: rejected, the prefix is not a contract.
- Reuse `Commercial`: rejected, that kind is reserved for the direct API adapter.

## Consequences

A migration adds `CredentialKind` and `MaxUsdPerCall` and widens the `Kind` check constraint. The contract gains
`credentialKind` and `maxUsdPerCall`.
