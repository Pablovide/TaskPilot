# WS2 - Admin backend report

## Summary

ConfigureAiProvider and TestAiProvider handle `ClaudeCodeCli`: keep-stored credential rule, endpoint refusal, the three
new failure messages and the CLI version on success. The controller, DTO mapping and 400 field mapping from WS0 already
covered the new fields. Ollama behaviour unchanged. Worker: Claude Code (reassigned from Codex).

## Files

- Domain.Impl `Agents/Providers`: `AiProviderCommands`, `AiProviderTester`, `AiProviderTestOutcome` (comment).
- Api: `Contracts/Admin/AiProviderTestResult` (comment).
- Tests: `AiProviderCommandsTests`, `AiProviderTesterTests`, `AiProviderFakes`, `AiProviderHttpTests`.
- Docs: `docs/adr/0150-admin-backend-for-claude-code-cli.md`, this report.

## Decisions implemented

C2, C6, A4, A5, A12 (consumer side).

## Tests added

- Domain.Tests: `ConfigureClaudeCodeCliProtectsCredentialBeforeDomain`, `ConfigureClaudeCodeCliWithoutCredentialKindFails`,
  `ConfigureClaudeCodeCliWithEndpointFailsEndpointNotAllowed`, `ConfigureClaudeCodeCliOmittedCredentialKeepsStored`,
  `ConfigureClaudeCodeCliOmittedCredentialOfAnotherKindFails`,
  `ConfigureSwitchToClaudeCodeCliDoesNotReuseAnotherProvidersKey`, `ConfigureSwitchFromClaudeCodeCliToOllamaKeepsWorking`,
  `ReadModelExposesCredentialKindAndMaxUsdNeverSecret`, `TesterAuthenticationFailedReturnsAuthMessage`,
  `TesterProviderNotInstalledReturnsNotInstalledMessage`, `TesterBudgetExceededReturnsBudgetMessage`,
  `TesterSuccessAppendsRuntimeDescription`, `TesterOllamaSuccessMessageUnchanged`.
- Api.Tests: `ConfigureClaudeCodeCliReturns200AndGetHidesCredential`, `ConfigureClaudeCodeCliWithEndpointReturns400`,
  `ConfigureClaudeCodeCliWithoutCredentialKindReturns400`, `ConfigureWithNonPositiveMaxUsdReturns400`,
  `MemberGets403OnClaudeCodeCliConfigure`.

## ADRs written

0150.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain 2396 passed; Api 824 passed, 14 skipped (live tests) |
| web `npm ci`, `lint`, `typecheck`, `build` | pass |
| web raw-colour grep | not needed, no web file touched |
| Real CLI version in the test message | NOT RUN: `IAiProviderRuntimeInfo` is WS1's; tested with a fake |

## DECISION items

- An omitted credential is kept for the CLI only if the stored config is already the CLI with the same credential kind
  (rejected: reusing another provider's key, or passing an API key as an OAuth token). After CLI -> Ollama -> CLI the
  credential must be entered again.
- Unparsable endpoint text on the CLI kind is `EndpointNotAllowed` (rejected: `EndpointInvalid`).
- Success message is `Connection OK (<description>).`, omitted when there is no description (rejected: a new field).
- The description is outside `latencyMs`; a 60 s cap hit while reading it keeps the success (rejected: failing the test).
- `IAiProviderRuntimeInfo` is an optional constructor dependency (rejected: a required one, which breaks
  `TestAiProvider` until WS1 registers it).
- Switching from the CLI to Ollama or Commercial still keeps the stored credential (3.5a rule, unchanged). A future
  `Commercial` adapter should not accept a credential saved for the CLI.

## Requests for changes outside owned files

- Lead (required): `docs/api/modules/admin.yaml`, `AiProviderTestResult.message` says "present only when `ok` is false" and
  has an `enum` of failure strings, so the CLI success message violates the contract. Drop the `enum` (or move it to the
  description only), document `Connection OK (<runtime description>).` for `ok: true`, then re-bundle and regenerate what
  depends on it.
- Lead: add ADR 0150 to `docs/adr/README.md`.
- WS1 / lead: register `IAiProviderRuntimeInfo` in the Api; without it the success message has no version.
- WS4: after changing the credential type or switching to the CLI, the credential field is required; show `message` on
  success too.
