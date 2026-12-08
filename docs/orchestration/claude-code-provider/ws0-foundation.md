# WS0 - Foundation (agent: Claude Code)

Read `shared-rules.md`, then `contract.md` (C1-C10, A1-A17). Branch from `feat/claude-code-provider`. Report: `ws0-report.md`.

## Owns

- Domain.Contracts: `ProviderKind.ClaudeCodeCli = 2` (appended); new `CredentialKind { ApiKey = 0, OAuthToken = 1 }`;
  `AiProviderConfig` gains `CredentialKind?` and `MaxUsdPerCall` (decimal?) through `Configure` / `Update` with the C2 + A4
  rules; `AgentErrors.EndpointNotAllowed`, `CredentialKindRequired`, `MaxUsdInvalid`; `LlmErrors.AuthenticationFailed`,
  `ProviderNotInstalled`, `BudgetExceeded`; `AiProviderTestMessages` constants of A5; `LlmCompletion<T>.ReportedCostUsd` and
  `LlmFailure.ReportedCostUsd` (optional, A3); `AgentRun.ReportedCostUsd` + `AddUsage(usage, model, reportedCostUsd, now)`
  (existing overloads kept); `IAiProviderRuntimeInfo` port (A12).
- Domain.Impl plumbing only (A3): StructuredCallHelper, RunUsageCommit, AgentRunSession pass the reported cost;
  `AgentRunFinishedActivityHandler` prefers `run.ReportedCostUsd`. Admin services keep compiling (pass null / the new
  parameters through; WS2 does their behaviour).
- Infrastructure.Contracts: `Processes/IProcessRunner`, `ProcessRunRequest`, `ProcessRunResult` (A8).
- Persistence configuration for the new columns (`AiProviderConfigConfiguration`, AgentRun configuration): you may edit
  them; the lead writes the migration (A10) - do NOT add one.
- Contract C9: `docs/api/modules/admin.yaml` (ProviderKind enum value `ClaudeCodeCli`, `credentialKind`, `maxUsdPerCall`,
  `apiKey` description, the three new TestAiProvider messages, new 400 codes), `docs/api/**` error lists, `docs/conventions.md`
  (or wherever the error table lives) rows for every new code; re-bundle (`npx -y @redocly/cli@latest lint docs/api/openapi.yaml`,
  bundle to `docs/api/dist/openapi.bundled.yaml` and `--ext json -o src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`);
  API contract DTOs (`ConfigureAiProviderRequest`, `AiProvider`, mappings) carry the new fields so parity stays green.
- ADRs 0145 (ClaudeCodeCli kind + config), 0146 (child processes only via IProcessRunner; amends the "no Process.Start in
  production code" review rule; git still never executed; ADR 0009 unchanged), 0147 (reported cost, A3). Do NOT edit
  docs/adr/README.md (lead).
- `docs/architecture/ai-claude-code-cli.md` skeleton (headings: Flow, Invocation, Security model, Output and error mapping,
  Cost, Limits and differences from Ollama, Operations) with the contract facts; WS1/WS3 fill details.

## Tests (named; Domain.Tests unless stated)

- `ProviderKindValuesAreStable` (Commercial 0, Ollama 1, ClaudeCodeCli 2)
- `ConfigureClaudeCodeCliWithOAuthTokenSucceeds`, `ConfigureClaudeCodeCliWithApiKeySucceeds`
- `ConfigureClaudeCodeCliWithoutCredentialFailsApiKeyRequired`
- `ConfigureClaudeCodeCliWithoutCredentialKindFailsCredentialKindRequired`
- `ConfigureClaudeCodeCliWithEndpointFailsEndpointNotAllowed`
- `ConfigureWithModelOver200CharactersFailsModelInvalid` (A4)
- `ConfigureWithNonPositiveMaxUsdFailsMaxUsdInvalid`
- `ConfigureOllamaIgnoresCredentialKind`
- `UpdateToClaudeCodeCliRaisesAiProviderConfigChanged`
- `LlmErrorsNewCodesHaveFailureTypeAndStableCodes` (the three codes)
- `AiProviderTestMessagesNewConstantsMatchContract` (or extend the existing contract-text test)
- `AddUsageAccumulatesReportedCost`, `AddUsageWithoutReportedCostKeepsNull`
- `StructuredCallHelperPassesReportedCostOfEveryAttempt` (success and InvalidOutput attempt)
- `RunFinishedActivityPrefersReportedCostOverPricing`, `RunFinishedActivityWithoutReportedCostUsesPricing`,
  `RunFinishedActivityOllamaStillZero`
- Api.Tests: contract/parity tests stay green with the new fields; `ConfigureAiProviderRequestMapsCredentialKindAndMaxUsd`.

## Done when

Commands of shared-rules pass; redocly lint 0 errors 0 warnings; report lists every test and ADR above.
