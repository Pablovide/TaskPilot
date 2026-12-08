# Contract - AI provider: Claude Code CLI (commercial models)

Section 2 of the orchestration prompt (verbatim), then the lead amendments A1-A17 from the phase 1 probe and code reading.
Amendments win where they are more specific; they never relax a security rule.

## Section 2 (verbatim)

C1  Scope. Built: `ProviderKind.ClaudeCodeCli` (appended enum value, existing values unchanged), an
    `ILlmClient` adapter that runs the Claude Code CLI in headless mode as a child process in the
    Api (TestAiProvider) and the Worker (agent runs), its configuration, credential handling,
    error/usage/cost mapping, the admin form for it, Docker images with the CLI, deterministic E2E
    with a fake CLI, opt-in live tests and a live G6 smoke. Not built: the direct Anthropic API
    adapter (`Commercial` keeps answering "not supported yet"), streaming, multi-turn sessions,
    `--resume`, any CLI tool use (the CLI is a pure text-in / JSON-out model gateway here), MCP,
    per-project providers (the provider stays installation-wide, Pablo's decision of 05/10/2026).
C2  Domain and contract (provider neutral).
    - `AiProviderConfig` for ClaudeCodeCli: `Model` required (1-200, free text: alias or full name),
      `Endpoint` must be null (Agents.EndpointNotAllowed if given, or ignore with a DECISION),
      credential required (`Agents.ApiKeyRequired` reused) and a new `CredentialKind
      { ApiKey, OAuthToken }` (nullable for other kinds; migration), `MaxTokensPerRun` as today,
      new optional `MaxUsdPerCall` (decimal, > 0, nullable).
    - ConfigureAiProvider / GetAiProvider contract: additive fields `credentialKind`,
      `maxUsdPerCall`; `apiKey` stays the write-only credential field (description updated: "API
      key or OAuth token, depending on credentialKind"); omitted credential keeps the stored one
      (3.5a rule); GET returns `hasApiKey` and `credentialKind`, never the secret.
    - New error codes only if no existing one fits: `Llm.AuthenticationFailed` (credential rejected
      or expired), `Llm.ProviderNotInstalled` (CLI binary missing or wrong version),
      `Llm.BudgetExceeded` (`--max-budget-usd` reached). Each with a conventions row, a sanitized
      TestAiProvider message and a unit test.
C3  Invocation (one CLI process per `ILlmClient.CompleteAsync<T>` call, exactly one provider attempt
    as O3 requires; retries stay in StructuredCallHelper).
    - Arguments (built by one pure, unit-tested `ClaudeCodeArgumentsBuilder`; never through a shell,
      always `ProcessStartInfo.ArgumentList`): `-p`, `--output-format json`, `--json-schema <schema
      JSON from LlmOutputSchema>`, `--model <config.Model>`, `--system-prompt <the request's system
      prompt>` (replaces Claude Code's default prompt), `--tools ""`, `--disallowedTools "mcp__*"`,
      `--strict-mcp-config`, `--permission-mode dontAsk`, `--no-session-persistence`,
      `--max-turns <Ai__ClaudeCode__MaxTurns, default 3>` (structured output may need an internal
      turn: the probe of phase 1 records the minimum that works, DECISION),
      `--max-budget-usd <MaxUsdPerCall>` when set, `--bare` ONLY when CredentialKind = ApiKey
      (bare mode does not read the OAuth token). `MaxOutputTokens` and `Temperature` have no CLI
      flag: record the DECISION (not enforced by the CLI; TaskPilot's budget check still uses
      them, and actual usage is recorded).
    - The conversation (the request's user/assistant messages, already delimited by the
      PromptBuilder) is written to the process's STDIN as one text block with explicit role
      markers (DECISION on the exact format, golden-tested), never as an argument (process lists
      are visible; argument length limits). Over 9 MB -> `Llm.ContextTooLarge` before starting.
    - Environment: start from an EMPTY environment, then set only PATH, HOME and
      `CLAUDE_CONFIG_DIR` (both a per-call temp directory under `Ai__ClaudeCode__WorkRoot`, owned by
      the non-root user, deleted after the call), the credential variable
      (`CLAUDE_CODE_OAUTH_TOKEN` or `ANTHROPIC_API_KEY`, never both), the documented variables that
      disable auto-update and non-essential traffic (verify their names in the env-vars docs of the
      pinned version, record which), and proxy variables only if they exist in the host process.
      Working directory: that empty temp directory (so no CLAUDE.md, .mcp.json, hooks or settings
      of any repository or user can load; `--setting-sources` set to the most restrictive value the
      pinned version accepts, DECISION).
    - Execution through a new port `IProcessRunner` (Infrastructure.Contracts) with one
      implementation in Infrastructure.Impl: stdin write, stdout/stderr capture capped at
      `Ai__ClaudeCode__MaxOutputBytes` (default 4 MB; over -> kill, `Llm.InvalidOutput`), timeout
      `Ai__ClaudeCode__RequestTimeoutSeconds` (default 600), cancellation from the caller's token:
      SIGINT, then SIGTERM after 5 s, then kill the process tree; exit code and duration returned.
      Concurrency: a process-wide semaphore `Ai__ClaudeCode__MaxConcurrency` (default 2).
    - ADR: amend the "no Process.Start in production code" rule: allowed ONLY inside the
      IProcessRunner implementation, used ONLY by the Claude Code adapter; the phase 4 grep becomes
      "Process.Start / ProcessStartInfo appear only in that file"; git is still never executed.
C4  Output mapping (pure `ClaudeCodeResultParser`, unit tested on recorded fixtures).
    - Exit 0 and JSON with `structured_output` -> serialize it and run it through the existing
      strict parse + schema validator into `T` (same rules as Ollama); no `structured_output` ->
      try the `result` text with the same strict parser; still invalid -> `Llm.InvalidOutput` with
      the raw text kept in the failure metadata (so the retry helper appends the validation error).
    - Usage: input, output and cache tokens from `usage` into TokenUsage (cache read/creation
      counted as input, DECISION documented); Model = the model reported in the per-model breakdown
      (fallback: config.Model); cost = `total_cost_usd` (the CLI's client-side estimate) into a new
      optional `LlmCompletion.ReportedCostUsd`; `ILlmPricing` prefers it when present (activity
      `EstimatedCostUsd`), labelled in docs as an estimate, which for a subscription token is not
      an invoice.
    - Errors: non-zero exit, `is_error`-like flags or an error result -> classify from the result
      text / error category (authentication_failed, oauth_org_not_allowed, billing_error ->
      Llm.AuthenticationFailed; rate_limit, overloaded -> Llm.RateLimited; model_not_found ->
      Llm.ModelNotAvailable; max output / context errors -> Llm.ContextTooLarge; budget cap ->
      Llm.BudgetExceeded; executable not found / exec format -> Llm.ProviderNotInstalled; timeout,
      network, server_error, unknown -> Llm.ProviderUnavailable). Cancellation by the caller ->
      OperationCanceledException. Sanitized messages only; stderr and stdout never reach a
      response, and are logged only at Debug in Development, with the credential scrubbed.
    - The exact JSON field names are taken from the recorded probe output of phase 1 (scrubbed
      fixture committed); the parser tolerates unknown fields and missing optional ones.
C5  Factory and runtime. The 3.5a factory returns the ClaudeCodeCli client for that kind; the
    client cache key gains the credential kind and a hash of the protected credential so a change
    invalidates it (AiProviderConfigChanged). Nothing in Domain.Impl, the runtime, the analyst or
    the pipeline changes. The run's token budget still works from reported usage; per-call
    `--max-budget-usd` is an extra money guard, not a replacement.
C6  Admin operations. ConfigureAiProvider validates C2; the credential is protected with
    ISecretProtector before the domain (3.5a); TestAiProvider runs the existing tiny structured
    completion through the real client (60 s cap, limiter unchanged) and returns ok, kind, model,
    latency and, for this kind, the CLI version (`claude --version`, cached) in the message on
    success; failures with the C2/C4 sanitized messages.
C7  Web (admin "AI provider" tab, tokens only, a11y as before). Kind options: Ollama, "Claude Code
    (CLI)", Commercial API (disabled, "Available in a later iteration"). For Claude Code: model
    input with suggestions `sonnet`, `opus`, `haiku` (datalist; free text allowed), credential type
    radio ("Subscription token (claude setup-token)" / "Console API key"), credential field
    write-only with the "stored" state and "Stored encrypted, never shown again", optional "Max USD
    per call", max tokens per run; endpoint hidden; a short help text: how to get each credential
    and that task text, comments and repository context are sent to Anthropic when this provider
    is active (report 1.3). Timeline chips already show model, tokens and cost.
C8  Docker and configuration.
    - api and worker images: install the Claude Code CLI at a pinned version (build arg
      `CLAUDE_CODE_VERSION`, default the latest stable at the time of the run, recorded), with the
      official native installer or the npm package (architect's call: whichever works on the
      aspnet:10.0 Debian runtime stage without bloating it; record size before/after), executable
      on PATH for the non-root user, auto-update disabled. A startup log line in both services:
      "Claude Code CLI <version> available" or "not available" (never fails startup: the provider
      being unusable is a runtime condition, as with Ollama).
    - `Ai__ClaudeCode__ExecutablePath` (default `claude`), `WorkRoot` (default /tmp/taskpilot-claude,
      tmpfs-friendly), `MaxTurns`, `RequestTimeoutSeconds`, `MaxConcurrency`, `MaxOutputBytes` in
      .env.example with safe defaults; no credential in .env.example (it lives encrypted in the
      database). Seed: `Seed__AiProvider=claude-code` is NOT added (credentials must not be
      seeded).
    - running-locally.md: how to get a subscription token (`claude setup-token`) or a Console key,
      how to configure the provider in Admin, how to switch back to Ollama, costs/limits note,
      privacy note, how to run the live tests (`TASKPILOT_CLAUDE_CODE_TOKEN`,
      `TASKPILOT_CLAUDE_CODE_CREDENTIAL`).
C9  Contract, errors, docs. All changes in docs/api (admin.yaml schemas and descriptions, new error
    codes), re-bundled, lint 0/0, the Api.Tests JSON fixture regenerated, authorization parity
    green, runtime-vs-contract parity with no differences, conventions rows, a unit test per new
    error, coverage.md updated. Migration for C2 fields; db/init regenerated by the lead. Docs:
    ai-layer.md (new adapter, invocation, isolation, mapping table, cost semantics), a new
    docs/architecture/ai-claude-code-cli.md (flow, security model: no tools, empty env, temp dirs,
    stdin, credential handling; limits; known differences from Ollama: no temperature/max-output
    control), overview.md (CLI inside api/worker, outbound HTTPS to Anthropic), docs/domain/
    activity.md (cost from the CLI estimate).
C10 Tests (no new packages).
    - Domain.Tests: ProviderKind value appended (integers of existing values unchanged), C2 rules,
      new errors.
    - Domain.Impl unit tests: admin services for the new kind (credential kind required, endpoint
      refused, keep stored credential, protected before the domain), pricing preference for the
      reported cost.
    - Infrastructure tests with a fake IProcessRunner: arguments builder (every flag, `--bare` only
      for ApiKey, no credential anywhere in the arguments), environment builder (empty base, only
      the allowed variables, exactly one credential variable), stdin format golden test, parser on
      recorded fixtures (success with structured_output, success with result text only, invalid
      JSON, schema violation, auth error, rate limit, model not found, budget exceeded, non-zero
      exit with plain text, empty output, oversized output), timeout -> kill path, cancellation ->
      OperationCanceledException and process tree killed, concurrency limit, temp directories
      deleted on success, failure and cancellation, credential never in logs or exception text.
      IProcessRunner implementation tested against a tiny script created in a temp folder (echo
      stdin, sleep, exit codes); skipped on platforms where it cannot run, with the reason.
    - Fake CLI for E2E: `web/e2e/fixtures/fake-claude/` (Node built-ins only, its own node tests): an
      executable `claude` that accepts the C3 flags, validates that no tool is enabled and that the
      credential variable is present, reads stdin and answers with scripted JSON in the real CLI
      shape (taken from the scrubbed probe fixture), reusing the llm-stub's marker scenarios
      (`[stub:ask2]`, `[stub:ready]`, `[stub:garbage]`, `[stub:pipeline-pass]`,
      `[stub:pipeline-bounce1]`, ...) plus `[stub:cc-auth]` (auth error), `[stub:cc-budget]` and
      `[stub:cc-slow]`; mounted into the api and worker only in docker-compose.e2e.yml with
      `Ai__ClaudeCode__ExecutablePath` pointing at it.
    - API E2E (web/e2e/api-ai-claude-code.spec.ts): configure ClaudeCodeCli -> 201/200, GET never
      contains the credential and shows credentialKind; Test ok with the fake CLI; auth error ->
      ok false with the auth message; endpoint given -> 400; switch back to Ollama works; analyst
      ask2 -> ready and pipeline pass run end to end on the fake CLI with model, tokens and cost
      in the activity; member -> 403 on the three admin operations.
    - UI E2E (web/e2e/admin-ai-claude-code.spec.ts): configure through the form, test connection;
      screenshots 1440x900 (form empty, saved, test ok, test failed) to
      docs/orchestration/claude-code-provider/screens/.
    - Opt-in live tests (trait `LiveClaudeCode`, skipped unless `TASKPILOT_CLAUDE_CODE_TOKEN` is
      set): one call per output contract (AnalystOutput, PlannerOutput, ImplementerOutput,
      ReviewerOutput, plus the TestAiProvider schema) with model `haiku` to keep cost low; assert
      parse + validation, record tokens, latency and reported cost.
    - Live G6 smoke (opt-in, same variable, model `sonnet`): the analyst on the three seeded
      sample tasks and one pipeline hand-over on the small sample task against the linked test
      repository (the same tasks used with Ollama in 3.6/3.8 and post-38-fixes); record per run:
      outcome, questions/score or stages/loops, whether the diff validates, tokens, latency,
      reported cost, retries and the escalation reason if any; never a pass/fail gate.
    - The whole existing suite stays green with the e2e override and with `--profile ai`.

## Lead amendments (phase 1)

A1  Probe result (scratch image `aspnet:10.0` + official native installer, no credential: TASKPILOT_CLAUDE_CODE_TOKEN not set).
    Pinned version **2.1.339**. Every C3 flag is in `--help` except `--max-turns`, which is hidden but accepted (an unknown
    flag fails with `error: unknown option`). `--setting-sources ""` is accepted: use the empty value (C3 DECISION).
    `--max-turns` default stays 3; the minimum that works could not be measured without a credential (DECISION, re-measure in
    the live tests if a credential appears).
A2  Output shape (from the probe; `--output-format json`, one JSON object on stdout): `type` ("result"), `subtype`,
    `is_error` (bool), `api_error` (string category or null; probe: `"no_credential"`), `api_error_status` (HTTP status or
    null), `terminal_reason` (probe: `"api_error"`), `result` (text; the error text on failure), `structured_output` (when
    `--json-schema` and valid output; documented, not seen in the probe), `usage` {`input_tokens`, `output_tokens`,
    `cache_creation_input_tokens`, `cache_read_input_tokens`, ...}, `modelUsage` {"<model>": {`inputTokens`, `outputTokens`,
    `cacheReadInputTokens`, `cacheCreationInputTokens`, `costUSD`, ...}}, `total_cost_usd`, `num_turns`, `duration_ms`,
    `duration_api_ms`, `session_id`, `uuid`, plus many unknown fields. **`subtype` is "success" even when `is_error` is true**:
    the parser classifies on `is_error` / `api_error` / exit code, never on `subtype`. No credential -> exit 1, `is_error`
    true, `api_error` "no_credential", `result` "Not logged in · Please run /login" -> `Llm.AuthenticationFailed`.
    Fixtures: `src/TaskPilot.Api.Tests/Fixtures/claude-code/` and `web/e2e/fixtures/fake-claude/fixtures/`:
    `error-no-credential.probe.json` (live, scrubbed) and `success-structured.synth.json` (DECISION: fixtures not from a live
    probe for success, built from the probe shape + documented fields; `_synthesized` marks it). Workers add more fixtures in
    the same shape, each marked synthesized.
A3  Cost plumbing (ADR 0147; relaxes C5 "nothing in Domain.Impl changes" to plumbing only, no agent behaviour change):
    `LlmCompletion<T>` and `LlmFailure` gain optional `ReportedCostUsd` (decimal?, spent money is not lost on failure, like
    usage). `AgentRun.AddUsage(usage, model, reportedCostUsd, now)` accumulates `AgentRun.ReportedCostUsd` (decimal?, null
    until a call reports one); `StructuredCallHelper` / `RunUsageCommit` / `AgentRunSession` pass it through.
    `AgentRunFinishedActivityHandler`: cost = run `ReportedCostUsd` when not null, else 0 for Ollama, else `ILlmPricing`.
    `ILlmPricing`'s signature is unchanged: the preference lives at its single caller (DECISION; rejected: a new pricing
    signature that every caller would have to feed with a completion it does not have).
A4  C2 details: `Agents.EndpointNotAllowed` (400) when a ClaudeCodeCli config has an endpoint; `Agents.CredentialKindRequired`
    (400) when ClaudeCodeCli has no credential kind; `Agents.MaxUsdInvalid` (400) when `MaxUsdPerCall` <= 0. For other kinds
    `credentialKind` is ignored and stored null; `MaxUsdPerCall` is stored for any kind and used only by ClaudeCodeCli.
    Model length 1-200 is enforced for every kind (it was unbounded; DECISION: a stored 201+ model of an old row still loads).
A5  Errors: `Llm.AuthenticationFailed`, `Llm.ProviderNotInstalled`, `Llm.BudgetExceeded` (LlmErrors, Failure type), each
    with an `AiProviderTestMessages` constant: "The AI provider rejected the credential. Check it or create a new one.",
    "The Claude Code CLI is not installed or cannot run on this server.", "The call reached the configured maximum USD per
    call." Mapping to TestAiProvider: ok false, 200, as every other failure.
A6  Test locations (repo layout): infrastructure tests live in `src/TaskPilot.Api.Tests/Infrastructure/Ai/ClaudeCode/`
    (there is no Infrastructure.Tests project); fixtures in `src/TaskPilot.Api.Tests/Fixtures/claude-code/`.
A7  The IProcessRunner script tests need `sh`: skipped with the reason when no `sh` is found (Windows without Git Bash).
A8  Port (WS0, `TaskPilot.Infrastructure.Contracts/Processes/`): `IProcessRunner.RunAsync(ProcessRunRequest, CancellationToken)
    -> ProcessRunResult`. Request: `FileName`, `Arguments` (IReadOnlyList<string>), `Environment` (IReadOnlyDictionary<string,
    string>, REPLACES the inherited environment), `WorkingDirectory`, `StandardInput` (string), `Timeout`, `MaxOutputBytes`.
    Result: `ExitCode`, `StandardOutput`, `StandardError`, `Duration`, `TimedOut`, `OutputLimitExceeded`, `StartFailed`
    (executable missing / exec format). Caller cancellation: the runner kills the tree (SIGINT, SIGTERM after 5 s, kill) and
    then throws `OperationCanceledException`.
A9  ADRs: 0145 provider kind ClaudeCodeCli + config (C2), 0146 child processes only through IProcessRunner (amends the
    "no Process.Start" review rule; ADR 0009 git rule unchanged), 0147 reported cost (A3) - WS0; 0148 CLI invocation and
    isolation, 0149 output and error mapping - WS1; 0150 admin backend - WS2; 0151 CLI in the images - WS3; 0152 admin UI -
    WS4; 0153 fake CLI E2E - WS5.
A10 Migration (lead): `AiProviderConfigs.CredentialKind int NULL`, `MaxUsdPerCall decimal(18,6) NULL`,
    `AgentRuns.ReportedCostUsd decimal(18,6) NULL`, and any ProviderKind check constraint extended.
A11 Stdin format (WS1 DECISION, golden-tested), suggested: one block per message, `<<<USER>>>` / `<<<ASSISTANT>>>` on their own
    line, then the content, messages separated by a blank line, ending with a final line "Answer with the JSON object only."
    The system prompt goes only in `--system-prompt`.
A12 Runtime info port (WS0 defines in Domain.Contracts `Agents/Providers/IAiProviderRuntimeInfo`: `Task<string?>
    DescribeAsync(ProviderKind kind, CancellationToken ct)`; WS1 implements: "Claude Code CLI 2.1.339" for ClaudeCodeCli from a
    cached `claude --version` through IProcessRunner, null otherwise; WS2 appends it to the TestAiProvider success message;
    WS1 also provides `ClaudeCodeStartupLog` (an extension the lead calls from both Program.cs files).
A13 Factory (WS1): unprotects the credential with `ISecretProtector` when it creates the client; cache key (kind, model,
    credential kind, SHA-256 of the protected credential bytes, MaxUsdPerCall). `Commercial` unchanged.
A14 Fake CLI runtime: the api/worker images have no Node. WS5 must make the fake run INSIDE them with no change to the
    production images, e.g. an init service in docker-compose.e2e.yml copying a glibc `node` binary (node:22-bookworm-slim)
    into a shared volume and a bash wrapper `claude` -> `exec /opt/fake-node/node /opt/fake-claude/cli.mjs "$@"`; verify
    `docker compose exec worker /opt/fake-claude/claude --version` (DECISION in the report).
A15 Image install (WS3): native installer in a separate build stage (curl only there); copy the single versioned binary to
    `/usr/local/bin/claude` in the final stage; `DISABLE_AUTOUPDATER=1` in the image env; record sizes (probe scratch image
    with curl: 538 MB).
A16 Environment variable names used in the probe: `DISABLE_AUTOUPDATER=1`, `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1`
    (accepted, no error); WS1 verifies them against the env-vars docs of 2.1.339 and records the source.
A17 No credential in phase 1: the `LiveClaudeCode` tests and the G6 smoke are written but will be NOT RUN unless the variable
    appears later; nothing else depends on them.
