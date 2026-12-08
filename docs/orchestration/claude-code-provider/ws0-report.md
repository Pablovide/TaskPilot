# WS0 - Foundation report

## Summary

Domain types, rules, errors, reported-cost plumbing, ports, persistence configuration, API contract and DTOs, ADRs and the
architecture skeleton for the `ClaudeCodeCli` provider. No migration (lead). Ollama behaviour unchanged.

## Files

- Domain.Contracts: `ProviderKind`, `CredentialKind`, `IAiProviderRuntimeInfo`, `AiProviderConfig`,
  `AiProviderTestMessages`, `AgentErrors`, `LlmErrors`, `LlmCompletion`, `LlmFailure`, `AgentRun`.
- Domain.Impl: `StructuredCallHelper`, `RunUsageCommit`, `AgentRunSession`, `AgentRunFinishedActivityHandler`,
  `AiProviderCommands` and `AiProviderReadModel` (pass-through only).
- Infrastructure: `Contracts/Processes/{IProcessRunner,ProcessRunRequest,ProcessRunResult}`, `AiProviderConfigConfiguration`,
  `AgentRunConfiguration`.
- Api: `AiProvider`, `ConfigureAiProviderRequest`, `AiProviderMappings`, `AiProviderErrorFields`, `AiProviderController`.
- Docs: `admin.yaml`, `conventions.md`, `coverage.md`, both bundles, ADRs, `architecture/ai-claude-code-cli.md`.

## Decisions implemented

C2, C9 (contract part), A3, A4, A5 (errors and constants), A8, A12 (port).

## Tests added

- `AiProviderClaudeCodeTests`: `ProviderKindValuesAreStable`, `ConfigureClaudeCodeCliWithOAuthTokenSucceeds`,
  `ConfigureClaudeCodeCliWithApiKeySucceeds`, `ConfigureClaudeCodeCliWithoutCredentialFailsApiKeyRequired`,
  `ConfigureClaudeCodeCliWithoutCredentialKindFailsCredentialKindRequired`,
  `ConfigureClaudeCodeCliWithEndpointFailsEndpointNotAllowed`, `ConfigureWithModelOver200CharactersFailsModelInvalid`,
  `ConfigureWithNonPositiveMaxUsdFailsMaxUsdInvalid`, `ConfigureOllamaIgnoresCredentialKind`,
  `UpdateToClaudeCodeCliRaisesAiProviderConfigChanged`.
- `LlmErrorsTests`: `LlmErrorsNewCodesHaveFailureTypeAndStableCodes`, `AiProviderTestMessagesNewConstantsMatchContract`
  (message count updated from 6 to 9).
- `AgentRunReportedCostTests`: `AddUsageAccumulatesReportedCost`, `AddUsageWithoutReportedCostKeepsNull`.
- `StructuredCallHelperPassesReportedCostOfEveryAttempt`.
- `RunFinishedActivityPrefersReportedCostOverPricing`, `RunFinishedActivityWithoutReportedCostUsesPricing`,
  `RunFinishedActivityOllamaStillZero` (the former `OllamaCostIsZero`, renamed).
- Api.Tests: `ConfigureAiProviderRequestMapsCredentialKindAndMaxUsd`; the GET shape test lists the two new fields.

## ADRs written

0145, 0146, 0147.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain 2380 passed; Api 818 passed, 14 skipped (live tests) |
| `redocly lint docs/api/openapi.yaml` | valid, 0 warnings |
| web `npm run lint`, `typecheck`, `build` | pass |
| web raw-colour grep | not needed, no web file touched |
| Against a real database | NOT RUN: needs the lead's migration |

## DECISION items

- An endpoint on `ClaudeCodeCli` is refused, even a malformed one that parses as a URI (rejected: ignore it).
- `MaxUsdPerCall` is rounded to 6 decimals; one that rounds to 0 or overflows the column is `MaxUsdInvalid` (rejected: a
  database error on save).
- A negative reported cost is dropped and the sum capped (rejected: throwing after the tokens were spent).
- A cost reported without token counts is added with zero usage (rejected: losing the money).
- `LlmFailure.Usage`, `Model` and `ReportedCostUsd` are `init`, so WS1 can write
  `LlmFailure.Of(error) with { ... }` (rejected: more factories).
- `ProcessRunRequest` and `ProcessRunResult` are classes, not records, so `ToString` cannot print a credential.
- `Agents.ApiKeyRequired` text is now provider neutral; its code is unchanged.

## Requests for changes outside owned files

- Lead: migration (A10) including `CK_AiProviderConfigs_Kind` and the new `CredentialKind` check, then db/init. Until then
  the EF model has columns the database lacks. Add ADRs 0145-0147 to `docs/adr/README.md`.
- WS2: `AiProviderTester.MessageFor` does not map the three new errors yet (they answer the generic message), and the
  keep-stored-credential rule is unchanged.
- WS1: `LlmClientFactory` still answers "not supported yet" for `ClaudeCodeCli`.
- WS4: `AiProviderTab.tsx` should handle the third kind and the two new fields.
