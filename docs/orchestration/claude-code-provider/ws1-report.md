# WS1 - Claude Code CLI adapter report

Agent: Claude Code.

## Summary

The `ClaudeCodeCli` adapter is built: process runner, argument / environment / stdin builders, result parser, client,
factory branch, runtime info, startup log and DI extension. **It is not active until the lead calls `AddClaudeCode`**
(see requests); until then the factory still answers "not supported yet". No live call was made (no credential).

## Files

- `src/TaskPilot.Infrastructure.Impl/Processes/ProcessRunner.cs`
- `src/TaskPilot.Infrastructure.Impl/Ai/ClaudeCode/`: `ClaudeCodeOptions`, `ClaudeCodeArgumentsBuilder`,
  `ClaudeCodeEnvironmentBuilder`, `ClaudeCodeStdinFormatter`, `ClaudeCodeResultParser`, `ClaudeCodeWorkDirectory`,
  `ClaudeCodeLlmClient`, `ClaudeCodeClientFactory`, `ClaudeCodeRuntimeInfo`, `ClaudeCodeStartupLog`,
  `ClaudeCodeServiceCollectionExtensions`
- `src/TaskPilot.Infrastructure.Impl/Ai/LlmClientFactory.cs`
- `src/TaskPilot.Api.Tests/Infrastructure/Ai/ClaudeCode/`, 9 synthesized fixtures in `Fixtures/claude-code/`
- `docs/adr/0148`, `docs/adr/0149`, `docs/architecture/ai-claude-code-cli.md`

## Decisions implemented

C3, C4, C5, A1, A2, A6, A7, A8, A11, A12, A13, A16, and the lead's budget note (`error_max_budget_usd` or "budget" in the
error text with no `api_error`). Any model string the domain accepts is passed through.

## Tests added

- Arguments: `ArgumentsContainEveryRequiredFlag`, `ArgumentsUseBareOnlyForApiKey`, `ArgumentsAddMaxBudgetOnlyWhenSet`,
  `ArgumentsNeverContainTheCredential`, `ArgumentsPassSchemaAndSystemPromptAsSingleArguments`,
  `ArgumentsUseEmptySettingSources`
- Environment: `EnvironmentStartsEmptyAndSetsOnlyAllowedVariables`, `EnvironmentSetsOAuthVariableForOAuthToken`,
  `EnvironmentSetsApiKeyVariableForApiKey`, `EnvironmentNeverSetsBothCredentialVariables`,
  `EnvironmentCopiesProxyVariablesOnlyWhenPresent`, `EnvironmentDisablesAutoUpdateAndNonEssentialTraffic`
- Stdin: `StdinFormatMatchesGolden`, `StdinOver9MbFailsContextTooLargeWithoutStartingProcess`
- Parser: `ParserReadsStructuredOutput`, `ParserFallsBackToResultText`, `ParserInvalidJsonIsInvalidOutputWithRawText`,
  `ParserSchemaViolationIsInvalidOutputWithDetail`, `ParserNoCredentialProbeIsAuthenticationFailed`,
  `ParserAuthenticationFailedIsAuthenticationFailed`, `ParserRateLimitIsRateLimited`, `ParserOverloadedIsRateLimited`,
  `ParserModelNotFoundIsModelNotAvailable`, `ParserBudgetExceededIsBudgetExceeded`, `ParserContextErrorIsContextTooLarge`,
  `ParserNonZeroExitWithPlainTextIsProviderUnavailable`, `ParserEmptyOutputIsProviderUnavailable`,
  `ParserIgnoresSubtypeSuccessWhenIsError`, `ParserCountsCacheTokensAsInput`, `ParserTakesModelFromModelUsage`,
  `ParserFallsBackToConfiguredModel`, `ParserReadsTotalCostUsd`, `ParserToleratesUnknownAndMissingOptionalFields`
- Client: `ClientOversizedOutputIsInvalidOutput`, `ClientTimeoutIsTimedOutFailure`,
  `ClientCancellationThrowsOperationCanceled`, `ClientStartFailedIsProviderNotInstalled`, `ClientLimitsConcurrency`,
  `ClientDeletesTempDirectoriesOnSuccess`, `ClientDeletesTempDirectoriesOnFailure`,
  `ClientDeletesTempDirectoriesOnCancellation`, `ClientNeverLogsTheCredential`,
  `ClientFailureTextNeverContainsTheCredential`, `ClientReturnsUsageAndCostOnInvalidOutput`
- Factory: `FactoryReturnsClaudeCodeClientForClaudeCodeCli`, `FactoryCacheKeyChangesWithCredential`,
  `FactoryCacheKeyChangesWithCredentialKind`, `FactoryCommercialStillNotSupportedYet`,
  `RegistrationGivesTheLlmFactoryTheClaudeCodeProvider`
- Process runner: `ProcessRunnerEchoesStdin`, `ProcessRunnerReturnsExitCode`, `ProcessRunnerKillsOnTimeout`,
  `ProcessRunnerKillsTreeOnCancellation`, `ProcessRunnerCapsOutput`, `ProcessRunnerUsesOnlyGivenEnvironment`,
  `ProcessRunnerMissingExecutableIsStartFailed`
- Runtime info: `RuntimeInfoDescribesClaudeCodeVersionAndCachesIt`, `RuntimeInfoNullForOllama`
- Live (skipped): `LiveAnalystOutputParses`, `LivePlannerOutputParses`, `LiveImplementerOutputParses`,
  `LiveReviewerOutputParses`, `LiveConnectionProbeParses`

## ADRs written

0148, 0149.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain 2380 passed; Api 876 passed, 19 skipped (live) |
| web `npm ci`, `lint`, `typecheck`, `build` | pass (no web file touched, so no colour grep) |
| grep `ProcessStartInfo` / `new Process` in production code | only `ProcessRunner.cs` |
| Real CLI 2.1.339 on Windows, no credential, every flag, with and without `--bare` | accepted; `no_credential`, exit 1 |
| Process runner on Linux (SIGINT / SIGTERM path, `/proc` children) | NOT RUN: tests ran on Windows with Git `sh`, which takes the tree-kill path only |
| `LiveClaudeCode` tests | NOT RUN: no `TASKPILOT_CLAUDE_CODE_TOKEN` |

## DECISION items

- `MaxOutputTokens` / `Temperature` not enforced (no flag).
- Stdin content is verbatim; text resembling a role marker is not escaped.
- A system prompt of 128 KiB or more is `Llm.ContextTooLarge` (Linux argument limit; rejected: moving it to stdin).
- `LlmClientFactory` takes the Claude Code factory as an optional dependency, so nothing changes until it is registered
  (rejected: editing `AddAi`, a lead-owned DI file).
- An undecryptable or multi-line stored credential is `Llm.AuthenticationFailed`.
- An unusable work root is `Llm.ProviderNotInstalled`; a directory that cannot be deleted does not fail the call.
- No usage on success: estimated as for Ollama. Several models: the one with most output tokens.
- Only a successful `--version` is cached.
- A child that keeps a pipe open after the CLI exits is not waited for beyond 2 s.
- The output cap is shared by stdout and stderr.

## Requests for changes outside owned files

- Lead: call `services.AddClaudeCode(configuration)` (namespace `TaskPilot.Infrastructure.Ai.ClaudeCode`) after
  `AddAiSecretsAndPricing(configuration)` in `AddInfrastructure`. **Required.** If another workstream registers a
  fallback `IAiProviderRuntimeInfo`, this call must come after it or the fallback must use `TryAdd`.
- Lead: in both `Program.cs`, after `builder.Build()`: `await app.Services.LogClaudeCodeCliAsync();`.
- Lead: add ADRs 0148 and 0149 to `docs/adr/README.md`.
- Lead / WS3: the work root must be writable by the non-root user of both images; verify one cancellation on Linux.
