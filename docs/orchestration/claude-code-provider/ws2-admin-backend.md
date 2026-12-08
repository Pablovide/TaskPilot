# WS2 - Admin backend (agent: Codex)

Read `shared-rules.md` (it applies to you exactly as to Claude Code workers: never prompt, commit on your branch with the
configured identity, no agent attribution, no Co-Authored-By, never push), `contract.md` (C2, C6, A4, A5, A12), then
`AiProviderCommands`, `AiProviderQueries`, `AiProviderTester`, `AiProviderReadModel`, `AiProviderController`, the API admin DTOs
and their tests (`AiProviderCommandsTests`, `AiProviderTesterTests`, `AiProviderHttpTests`). Branch from the integrated WS0.
Report: `ws2-report.md` (state Codex version and mode).

## Owns

- `src/TaskPilot.Domain.Impl/Agents/Providers/**`: ConfigureAiProvider for ClaudeCodeCli (credential kind passed to the domain;
  credential protected with `ISecretProtector` BEFORE the domain; omitted credential keeps the stored one only when the kind
  does not change to ClaudeCodeCli from a kind whose stored key is not a CLI credential - DECISION, document it; endpoint
  refused through the domain error), read model with `credentialKind`, `maxUsdPerCall`, `hasApiKey`; `AiProviderTester`:
  maps the three new errors to the A5 messages, and on success appends the runtime description (A12,
  `IAiProviderRuntimeInfo`) to the message, e.g. "Connection OK (Claude Code CLI 2.1.339)." (DECISION on exact text; keep the
  Ollama text unchanged).
- `src/TaskPilot.Api/Controllers/Admin/AiProviderController.cs` and `src/TaskPilot.Api/Contracts/Admin/**` only where WS0 did
  not already map the new fields; error-to-HTTP mapping for the new 400 codes.
- ADR 0150 (admin backend for ClaudeCodeCli: credential kind, keep-stored rule, test message, runtime info).

## Tests (named)

Domain.Tests: `ConfigureClaudeCodeCliProtectsCredentialBeforeDomain`, `ConfigureClaudeCodeCliWithoutCredentialKindFails`,
`ConfigureClaudeCodeCliWithEndpointFailsEndpointNotAllowed`, `ConfigureClaudeCodeCliOmittedCredentialKeepsStored`,
`ConfigureSwitchFromClaudeCodeCliToOllamaKeepsWorking`, `ReadModelExposesCredentialKindAndMaxUsdNeverSecret`,
`TesterAuthenticationFailedReturnsAuthMessage`, `TesterProviderNotInstalledReturnsNotInstalledMessage`,
`TesterBudgetExceededReturnsBudgetMessage`, `TesterSuccessAppendsRuntimeDescription`, `TesterOllamaSuccessMessageUnchanged`.
Api.Tests: `ConfigureClaudeCodeCliReturns200AndGetHidesCredential`, `ConfigureClaudeCodeCliWithEndpointReturns400`,
`ConfigureClaudeCodeCliWithoutCredentialKindReturns400`, `ConfigureWithNonPositiveMaxUsdReturns400`,
`MemberGets403OnClaudeCodeCliConfigure`.

## Done when

Commands of shared-rules pass; report lists every test and the ADR.
