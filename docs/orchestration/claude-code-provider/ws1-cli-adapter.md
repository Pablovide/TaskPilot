# WS1 - Claude Code CLI adapter (agent: Claude Code)

Read `shared-rules.md`, `contract.md` (C3, C4, C5, A1, A2, A6-A8, A11-A13, A16), then ADRs 0094-0099 (ILlmClient, factory,
cache, pricing), `MeaiLlmClient`, `LlmExceptionMapper`, `LlmClientFactory`, `AiProviderConfigChangedHandler`, the schema
parser/validator (`LlmOutputParser`, `LlmSchemaValidator`) and WS0's ports. Branch from the integrated WS0. Report:
`ws1-report.md`.

## Owns

- `src/TaskPilot.Infrastructure.Impl/Ai/ClaudeCode/**`: `ClaudeCodeOptions` (`Ai:ClaudeCode:ExecutablePath` "claude",
  `WorkRoot` "/tmp/taskpilot-claude", `MaxTurns` 3, `RequestTimeoutSeconds` 600, `MaxConcurrency` 2, `MaxOutputBytes`
  4194304), `ClaudeCodeArgumentsBuilder` (pure), `ClaudeCodeEnvironmentBuilder` (pure: empty base + PATH, HOME,
  CLAUDE_CONFIG_DIR, exactly one credential variable, A16 variables, proxy variables only if present in the host),
  `ClaudeCodeStdinFormatter` (A11, golden), `ClaudeCodeResultParser` (pure, A2; classify on `is_error` / `api_error` / exit
  code, never on `subtype`; unknown fields tolerated), `ClaudeCodeLlmClient` (semaphore, per-call temp dirs HOME and config
  under WorkRoot, deleted in `finally`, 9 MB stdin guard -> ContextTooLarge before start, request timeout = `LlmRequest.Timeout`
  ?? option, failures with usage/model/cost when the CLI answered, sanitized; stdout/stderr only at Debug in Development with
  the credential scrubbed), `ClaudeCodeRuntimeInfo` (IAiProviderRuntimeInfo, cached `--version`), `ClaudeCodeStartupLog`
  (extension: logs "Claude Code CLI <version> available" / "Claude Code CLI not available"; never throws).
- `src/TaskPilot.Infrastructure.Impl/Processes/ProcessRunner.cs` - THE ONLY file with `Process` / `ProcessStartInfo`
  (ArgumentList, `Environment.Clear()` then the request's variables, redirected stdin/stdout/stderr, capped capture, timeout,
  cancellation: SIGINT -> SIGTERM after 5 s -> `Kill(entireProcessTree: true)`; on Windows straight to the tree kill; start
  failure (Win32Exception / not found / exec format) -> `StartFailed`).
- `LlmClientFactory` ClaudeCodeCli branch + cache key (A13), DI registrations in your own extension class (the lead wires
  Program.cs; list the calls in your report).
- ADRs 0148 (invocation and isolation: arguments, env, cwd, stdin, setting sources, temp dirs, `--bare`, concurrency) and 0149
  (output, usage, cost and error mapping table). Fill the matching sections of `docs/architecture/ai-claude-code-cli.md`.
- Fixtures under `src/TaskPilot.Api.Tests/Fixtures/claude-code/` (add synthesized ones in the probe shape, marked).

## Tests (named; `src/TaskPilot.Api.Tests/Infrastructure/Ai/ClaudeCode/`)

Arguments: `ArgumentsContainEveryRequiredFlag`, `ArgumentsUseBareOnlyForApiKey`, `ArgumentsAddMaxBudgetOnlyWhenSet`,
`ArgumentsNeverContainTheCredential`, `ArgumentsPassSchemaAndSystemPromptAsSingleArguments`, `ArgumentsUseEmptySettingSources`.
Environment: `EnvironmentStartsEmptyAndSetsOnlyAllowedVariables`, `EnvironmentSetsOAuthVariableForOAuthToken`,
`EnvironmentSetsApiKeyVariableForApiKey`, `EnvironmentNeverSetsBothCredentialVariables`,
`EnvironmentCopiesProxyVariablesOnlyWhenPresent`, `EnvironmentDisablesAutoUpdateAndNonEssentialTraffic`.
Stdin: `StdinFormatMatchesGolden`, `StdinOver9MbFailsContextTooLargeWithoutStartingProcess`.
Parser: `ParserReadsStructuredOutput`, `ParserFallsBackToResultText`, `ParserInvalidJsonIsInvalidOutputWithRawText`,
`ParserSchemaViolationIsInvalidOutputWithDetail`, `ParserNoCredentialProbeIsAuthenticationFailed`,
`ParserAuthenticationFailedIsAuthenticationFailed`, `ParserRateLimitIsRateLimited`, `ParserOverloadedIsRateLimited`,
`ParserModelNotFoundIsModelNotAvailable`, `ParserBudgetExceededIsBudgetExceeded`, `ParserContextErrorIsContextTooLarge`,
`ParserNonZeroExitWithPlainTextIsProviderUnavailable`, `ParserEmptyOutputIsProviderUnavailable`,
`ParserIgnoresSubtypeSuccessWhenIsError`, `ParserCountsCacheTokensAsInput`, `ParserTakesModelFromModelUsage`,
`ParserFallsBackToConfiguredModel`, `ParserReadsTotalCostUsd`, `ParserToleratesUnknownAndMissingOptionalFields`.
Client (fake IProcessRunner): `ClientOversizedOutputIsInvalidOutput`, `ClientTimeoutIsTimedOutFailure`,
`ClientCancellationThrowsOperationCanceled`, `ClientStartFailedIsProviderNotInstalled`, `ClientLimitsConcurrency`,
`ClientDeletesTempDirectoriesOnSuccess`, `ClientDeletesTempDirectoriesOnFailure`, `ClientDeletesTempDirectoriesOnCancellation`,
`ClientNeverLogsTheCredential`, `ClientFailureTextNeverContainsTheCredential`, `ClientReturnsUsageAndCostOnInvalidOutput`.
Factory: `FactoryReturnsClaudeCodeClientForClaudeCodeCli`, `FactoryCacheKeyChangesWithCredential`,
`FactoryCacheKeyChangesWithCredentialKind`, `FactoryCommercialStillNotSupportedYet`.
ProcessRunner (real script, skipped without `sh`, A7): `ProcessRunnerEchoesStdin`, `ProcessRunnerReturnsExitCode`,
`ProcessRunnerKillsOnTimeout`, `ProcessRunnerKillsTreeOnCancellation`, `ProcessRunnerCapsOutput`,
`ProcessRunnerUsesOnlyGivenEnvironment`, `ProcessRunnerMissingExecutableIsStartFailed`.
Runtime info: `RuntimeInfoDescribesClaudeCodeVersionAndCachesIt`, `RuntimeInfoNullForOllama`.
Live (trait `LiveClaudeCode`, skipped unless `TASKPILOT_CLAUDE_CODE_TOKEN`; credential kind from
`TASKPILOT_CLAUDE_CODE_CREDENTIAL` oauth|apikey, default oauth; model `haiku`): `LiveAnalystOutputParses`,
`LivePlannerOutputParses`, `LiveImplementerOutputParses`, `LiveReviewerOutputParses`, `LiveConnectionProbeParses`; each writes
tokens, latency and reported cost to the test output.

## Done when

Commands pass; grep: `Process`/`ProcessStartInfo` only in ProcessRunner.cs; no credential variable value in any log call.
