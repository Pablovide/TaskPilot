# Status - AI provider: Claude Code CLI (commercial models)

Lead: Claude Code. Orchestrated with Orca (run run_abd04012c1e4). Resume: `/orchestration <phase>`. Every open point is a
DECISION line below. Contract: `contract.md` (section 2 verbatim + lead amendments A1-A17). Shared worker rules:
`shared-rules.md`.

## Environment

| Item | Value |
|---|---|
| Base branch | `feat/claude-code-provider` from `main` @ cbdaeba (PR #18 merged post-38-fixes; only Codex probe branches unmerged) |
| Precondition | every `docs/orchestration/*/status.md` has its last phase done: PASS |
| Baseline backend | build 0 warnings 0 errors; format clean; Domain 2358 + Api 817 passed, 14 skipped; 69 operations |
| Baseline web | lint, typecheck, build pass; llm-stub 30/30 (post-38 phase 7, same code) |
| Baseline Playwright | not rerun (DECISION B1): `main` = post-38-fixes 7e0aab7 + one spec line; post-38 phase 7: e2e override 305/27/1 (fixed in 7e0aab7), `--profile ai` 324/9/0 |
| Docker | 20.10.22 |
| `TASKPILOT_CLAUDE_CODE_TOKEN` | **no** (live tests and live smoke will be NOT RUN, A17) |
| Codex probe | PASS: SDK 10.0.301, Release 0 warnings, Codex GPT-6, approval `never`, sandbox danger-full-access (ctx_8fe0673ee2a3, branch `Pablovide/cc-provider-codex-probe` kept, worktree removed) |
| CLI probe | Claude Code **2.1.339** (native installer on aspnet:10.0 + curl: 538 MB scratch image); flags A1; output shape A2; no-credential call exit 1 `api_error` "no_credential" |

## Agents

| WS | Agent | Why |
|---|---|---|
| 0 Foundation | Claude Code | prompt |
| 1 CLI adapter | Claude Code | prompt |
| 2 Admin backend + pricing | Claude Code | Codex usage limit (B6) |
| 3 Docker + docs | Claude Code | Codex usage limit (B6) |
| 4 Admin UI | Claude Code | prompt |
| 5a Fake CLI | Claude Code | Codex usage limit (B6) |
| 5b E2E specs | Claude Code | prompt |
| Reviewer | Claude Code | prompt |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (precondition, baseline, branch, contract, probes, briefs) | done |
| 2 | WS0; integrate; migration; db/init | done (M1) |
| 3 | WS1-WS4 + WS5a in parallel; integrate WS1, WS2, WS3, WS5a, WS4 | done (M2) |
| 4 | Lead changes (ADR index, coverage, parity, greps) | done (M3) |
| 5 | WS5b specs on the e2e stack; live tests + G6 smoke if credential | done: WS5b merged f50ee4c; live tests and G6 smoke NOT RUN (no credential) |
| 6 | Cross-review (max 2 cycles) | done: review 1 (2 high, 7 low), review 2 (3 low): all fixed |
| 7 | Verification + final summary | done (summary below) |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| codex-probe | Codex | task_ff561e062b60 | ctx_8fe0673ee2a3 | `~/orca/workspaces/TaskPilot/cc-provider-codex-probe` (removed) |
| 0 | Claude Code | task_9deaafed8857 | ctx_696f8ef2912a | `~/orca/workspaces/TaskPilot/feat-cc-provider-ws0` (from b42a84f) |
| 1 | Claude Code | task_2dcfcc14cc29 | ctx_fc1075790d6b | `~/orca/workspaces/TaskPilot/feat-cc-provider-ws1` (from 544a4b7) |
| 2 (Codex, failed) | Codex | task_81b2473b0b7f | ctx_bb63702f54f2 | usage limit at start, no commit; worktree removed |
| 3 (Codex, failed) | Codex | task_1df647e3e4eb | ctx_d775c012cc72 | usage limit at start, no commit; worktree removed |
| 5a (Codex, failed) | Codex | task_8db5beb633d2 | ctx_f6eac0c0b015 | usage limit at start, no commit; worktree removed |
| 2 | Claude Code | task_7377d8367e7a | ctx_91ec52c3659e | `~/orca/workspaces/TaskPilot/feat-cc-provider-ws2-cc` (from 544a4b7) |
| 3 | Claude Code | task_1f7969d36799 | ctx_c858a9f733e2 | `~/orca/workspaces/TaskPilot/feat-cc-provider-ws3-cc` (from 544a4b7) |
| 4 | Claude Code | task_ce63fd447f83 | ctx_a4bdcde3d430 | `~/orca/workspaces/TaskPilot/feat-cc-provider-ws4` (from 544a4b7) |
| 5a | Claude Code | task_d916e9f2768e | ctx_895af7797631 | `~/orca/workspaces/TaskPilot/feat-cc-provider-ws5a-cc` (from 544a4b7) |

## DECISION lines (lead)

- DECISION B1 (Playwright baseline): not rerun; `main` is the post-38 phase-7 code (reviewed and fully run yesterday) plus one
  spec line. Rejected: a 35-minute double run that cannot differ.
- DECISION B2 (agents): WS2, WS3 and the WS5 fake CLI to Codex (probe passed); WS0, WS1, WS4, WS5 specs and the reviewer Claude
  Code.
- DECISION B3 (probe without credential): flags and output shape from the pinned binary itself; success fixtures synthesized
  in the probe shape and marked; `--max-turns` default 3 not measured (A1, A2, A17). Rejected: guessing the shape from docs
  alone (the probe showed `subtype` "success" on an error, which the docs do not say).
- DECISION B4 (C5 vs cost): per-call reported cost needs plumbing in AgentRun / StructuredCallHelper / the finished-activity
  handler; allowed as plumbing only (A3, ADR 0147). Rejected: leaving the CLI cost unrecorded, or a per-call activity entry.
- DECISION B5 (fake CLI runtime): the production images stay Node-free; the e2e override brings a node binary (A14).
- DECISION M1 (WS0 integration, 596f46f merged f00fb7e): every named test present (lead-checked by name), ADRs 0145-0147 (index
  rows added). Accepted DECISIONs: endpoint refused even when malformed; `MaxUsdPerCall` rounded to 6 decimals (0 after rounding
  or overflow -> MaxUsdInvalid); negative reported cost dropped, sum capped; cost without tokens kept with zero usage;
  `LlmFailure` usage/model/cost are `init`; process request/result are classes (no record `ToString` leaking a credential);
  `Agents.ApiKeyRequired` text provider neutral, code unchanged. Lead: migration `ClaudeCodeProvider` (CredentialKind int NULL +
  check (0,1), MaxUsdPerCall decimal(18,6), AgentRuns.ReportedCostUsd decimal(18,6), Kind check (0,1,2)); converted to a
  file-scoped namespace (IDE0161 is an error in this repo); db/init regenerated idempotent (BOM/CRLF stripped). Build 0
  warnings, format clean, Domain 2380 + Api 818 (14 skipped).
- DECISION B6 (Codex unavailable): the three Codex workers (WS2, WS3, WS5a) failed at their first turn with "Codex hit its usage
  limit", available again on 02/01/2027, after the CAT3 delivery (13/12/2026). Their worktrees had no commit; removed with
  `orca worktree rm`, the three dispatches closed as lost, and the workstreams re-dispatched to Claude Code from the same base
  (544a4b7) with the same briefs. Rejected: waiting for the reset (misses the deadline), or folding them into WS1/WS4 (owned
  files would overlap). The phase 1 probe passing minutes earlier did not predict the quota.
- WS2 done (Claude Code, 28b3ba4): all 16 named tests present (lead-checked), ADR 0150 (index row added). Held for the merge order
  (after WS1, which registers `IAiProviderRuntimeInfo`; WS2 made it an optional constructor dependency, accepted). Accepted
  DECISIONs: an omitted credential is kept for the CLI only when the stored config is already the CLI with the same credential
  kind (CLI -> Ollama -> CLI asks for it again); unparsable endpoint on the CLI kind is EndpointNotAllowed; success text
  `Connection OK (<runtime>).`. Lead fix from its finding (271b239): `AiProviderTestResult.message` was documented as
  failure-only with an enum of failure strings; the enum is dropped and the description covers the CLI success text; re-bundled,
  lint valid, fixture regenerated, Api 818 green.
- WS4 done (Claude Code, 4be8204): 3 named logic tests present, ADR 0152, components.md rows; raw-colour grep zero. Held (merges
  last). Its findings: `admin-ai-provider.spec.ts` asserts the old "Commercial (Available in a later iteration)" label (lead fixes
  it at the WS4 merge); the success-message contract gap was already fixed in 271b239.
- WS5a done (Claude Code, e123966): 13 named node tests present (fake 16/16), llm-stub 30/30, ADR 0153; wrapper committed 100755
  with LF; the worker image prints 2.1.339 through the fake and answers a scenario. Accepted DECISIONs: scenarios come from the
  running llm-stub over HTTP (stateful bounce/retry scenarios across processes; in-process fallback kept for its unit tests);
  the connection probe schema is answered by the fake itself; `cc-*` markers are also read from `--model` (the TestAiProvider
  prompt is fixed); the `cc-budget` shape (`subtype` error_max_budget_usd, exit 1, "Reached maximum budget") is an assumption,
  forwarded to WS1 (send to ctx_fc1075790d6b) so the parser maps it to BudgetExceeded. Held for the merge order (after WS1, WS3).
- WS3 done (Claude Code, d3c1aa8): ADR 0151; CLI 2.1.339 at /usr/local/bin/claude in both images (native installer in its own
  stage), version printed as uid 1654; image sizes api 349 -> 644 MB, worker 347 -> 642 MB (+295 MB each: the CLI is one
  self-contained binary). Accepted DECISIONs: compose commands with `-p taskpilot` from the worktree (stays inside this compose
  project); WorkRoot 0700; the aspnet:10.0 base is Ubuntu 24.04 (the brief said Debian; installer works unchanged); `.env.example`
  keys uncommented like the Ollama ones. Requests (lead, at merge): the six `Ai__ClaudeCode__*` keys and a tmpfs for WorkRoot on
  api and worker in docker-compose.yml; ADR index row; check docs vs ADRs 0148/0149 and the `Category=LiveClaudeCode` filter.
  Noted, no change: the 600 s request timeout is below the 900 s run timeout.
- WS1 done (Claude Code, b6d511f): all 63 named tests present (lead-checked by name; 5 live tests skipped without the token),
  ADRs 0148/0149; budget shape of WS5a mapped to BudgetExceeded. Accepted DECISIONs: MaxOutputTokens/Temperature not enforced
  (no flag); stdin content verbatim (role-marker look-alikes not escaped: the content is already delimited by the PromptBuilder
  and the CLI has no tools; flagged for review (b)); system prompt >= 128 KiB -> ContextTooLarge (Linux argument limit); the
  factory takes the Claude Code factory as an optional dependency; undecryptable or multi-line credential -> AuthenticationFailed;
  unusable work root -> ProviderNotInstalled; no usage on success -> estimated as for Ollama; several models -> the one with most
  output tokens; only a successful `--version` is cached; a child keeping a pipe open is not waited beyond 2 s; one output cap
  for stdout + stderr. NOT RUN by WS1: live tests, the Linux signal path (phase 5/6).
- DECISION M2 (phase 3 integration): merged WS1 145970f, then lead wiring ad5d08c (`AddClaudeCode(configuration)` after
  `AddAiSecretsAndPricing`, `await app.Services.LogClaudeCodeCliAsync()` after `Build()` in both Program.cs), WS2 9b7ee9f, WS3
  fae3de3, WS5a 2ad56ba, WS4 (no conflicts anywhere). Lead: compose keys and the 0700 tmpfs on api and worker (WS3 request,
  `compose config` valid with the e2e override); `admin-ai-provider.spec.ts` label "Commercial API (Available in a later
  iteration)" (WS4 finding); ADR index 0145-0153 in order; `ai-claude-code-cli.md` in the architecture index. Build 0 warnings,
  format clean, Domain 2396 + Api 882 (19 skipped: 14 Ollama live + 5 Claude Code live); web lint/typecheck/build; fake CLI 16/16.
- DECISION M3 (phase 4): coverage.md row (no new operation, still 69 / 66 implemented); runtime-vs-contract and authorization
  parity green (in Api.Tests); greps: no process type outside `Processes/ProcessRunner.cs` in production code; no SDK or process
  type in the Domain projects; no `"git"` invocation; `--bare` only inside the `CredentialKind.ApiKey` branch; no credential
  variable name in a log call. Clean.
- Phase 5: fresh e2e stack at 839f1df (`down -v`, `up -d --build --wait`, every service healthy, db-init exit 0 so the migration
  applies on a new database); api and worker both log "Claude Code CLI 2.1.339 available" (the fake through
  `Ai__ClaudeCode__ExecutablePath`). Two `taskpilot-ollama*` containers created at 13:40 by a worker's one-off compose run are
  left running (same project, not part of the e2e services) and go at the final teardown. WS5b dispatched (task_a6032676af80,
  ctx_f4a4de36cb46, from 839f1df). Credential absent: `LiveClaudeCode` tests and the G6 smoke NOT RUN (A17).
- DECISION W1 (WS5b blocker, ctx_f4a4de36cb46): the local `.env` has no `Secrets__EncryptionKey` (it predates 3.5a), compose
  passes an empty value, so api and worker each made their own ephemeral key and the worker could not decrypt the credential the
  api stored (analyst run Failed "The AI provider cannot run this request."). Pre-existing behaviour (Ollama needs no secret, so
  it never showed). Fix: `docker-compose.e2e.yml` gives api and worker one fixed TEST-ONLY key (the `.env.example` dev value) as
  the default; api and worker recreated; no ephemeral-key warning. Rejected: editing the user's `.env` (not ours), or a
  production default (a production key must never be a known value). Pablo's own stack still needs the key in `.env` for the CLI
  provider: running-locally.md already says so (line 162); listed in the final summary.
- WS5b done (Claude Code, 0546ad1, merged f50ee4c): all 17 named specs present (11 API, 6 UI), screenshots form-empty / form-saved
  / test-ok / test-failed (lead viewed form-saved: kind, model, credential type radios, privacy help, stored-credential hint,
  max USD, max tokens); fake credentials only. Suite in three batches: 325 passed, 27 skipped, 1 smoke login timeout passed on
  rerun; provider restored to the llm-stub. It needed one nudge (ended its turn while the suite ran; same as 3.8/post-38).
  Accepted DECISIONs: empty-form shot from an intercepted 404; `afterAll` restores the previous Ollama config; switch-back asserts
  the stored config; cost asserted from tokens with the fake's prices; the pipeline case skips without outbound network.
  Lead fixes from its findings: (1) the shared secrets key (W1) and a running-locally note that this provider needs
  `Secrets__EncryptionKey` in `.env`; (2) agent runs reported "The AI provider cannot run this request." for the three new
  errors: StructuredCallHelper now fails at once with `AuthenticationFailed` / `ProviderNotInstalled` / `BudgetExceeded`
  reasons (AgentRunReasons +3, test ClaudeCodeCliErrorsFailAtOnceWithSpecificReason x3, reason texts test, analyst.md rows).
- Review 1 (Claude Code, ctx_8138ec2bc96a, a36bc01): 2 high, 7 low; (a) FAIL, (b) FAIL, (c) (d) (e) PASS. Lead triage:
  - FIXED R1-01 (high, security): the CLI expands `@<path>` in stdin and sends the file to the provider even with
    `--tools ""` when not in `--bare` (OAuth, the UI default), so task text / comments / repository files could pull any file the
    app user can read (other projects' clones) into the prompt. Lead REPRODUCED on Linux with the worker image's CLI 2.1.339:
    canary file in a container, fake `/v1/messages` listener on the host via `ANTHROPIC_BASE_URL`: `@/tmp/canary.txt` -> canary
    sent; plain path -> not sent; `CLAUDE_CODE_DISABLE_ATTACHMENTS=1` -> not sent; `--settings` deny `Read(//**)`/`Read(~/**)`
    -> not sent; the final flag set (both) with OAuth and with API key + `--bare` -> reaches the API, canary not sent. Both
    mitigations kept (68347df); tests EnvironmentDisablesFileAttachments, ArgumentsDenyEveryFileRead (+ updated
    ArgumentsContainEveryRequiredFlag / EnvironmentStartsEmptyAndSetsOnlyAllowedVariables); ADR 0148 amendment (re-run the canary
    probe on every CLI upgrade); ai-claude-code-cli.md security model. `/proc/<pid>/environ` via `@` is covered by the same two
    mitigations (a standalone-container variant is not representative and was stopped).
  - R1-02 (high): the live G6 smoke spec did not exist -> sent back to WS5b (follow-up ctx_52cc55f787e8): written (7b2b4c7),
    skips cleanly without the token; the live run stays NOT RUN (no credential).
  - FIXED R1-03 (running-locally text), R1-04 (undecryptable credential logged as a warning with the error code only,
    LoggerMessage), R1-05 (admin.yaml / conventions: the ADR 0150 keep-credential exception; re-bundled, lint valid), R1-06
    (Development check shared with the secrets protector), R1-08 (duplicate coverage row removed), R1-09 (the fake CLI also
    refuses without `--setting-sources ""`, `--permission-mode dontAsk`, `--no-session-persistence`, the deny `--settings` and
    `CLAUDE_CODE_DISABLE_ATTACHMENTS=1`; tests `attachments enabled is refused`, `settings and session isolation missing is
    refused`; fake 18/18).
  - R1-07 (low): Linux cancellation path -> WS5b runs a `[stub:cc-slow]` cancel on the rebuilt stack (api + worker rebuilt from
    68347df).
  Build 0 warnings, format clean, Domain 2402 + Api 884 (19 skipped).
- WS5b follow-up (ctx_52cc55f787e8, merged acc0225): R1-02 `web/e2e/claude-code-live.spec.ts` (4 opt-in tests: three analyst
  samples of 3.6 and the Spoon-Knife pipeline sample; needs `TASKPILOT_CLAUDE_CODE_TOKEN` + `E2E_CLAUDE_CODE_LIVE=1` + a stack
  without the e2e override; skips when the api runs the fake or the stored provider is not Ollama; no trace/screenshot/video,
  token masked; afterwards the stored credential is overwritten with a dummy, then Ollama restored; `maxUsdPerCall` 1). Verified:
  skips cleanly with no token and with a fake token on the e2e stack. Live run NOT RUN (no credential). R1-07 VERIFIED on the
  rebuilt stack: a `[stub:cc-slow]` analyst run cancelled through the API ended Cancelled; `ps` in the worker shows no
  `claude`/`node` process and no zombie; `/tmp/taskpilot-claude` empty; provider restored; the 17 Claude Code specs pass.
- Review 2 dispatched (task_54eadc337075, ctx_acb999878182, from 723f337): confirm R1-01..R1-09 and try new `@` bypasses.
- Review 2 (Claude Code, ctx_acb999878182, last cycle): R1-01..R1-09 confirmed (R1-02 written, live NOT RUN; R1-07 from WS5b's
  stack evidence). New canary probes on CLI 2.1.339 with the adapter's exact flags and environment found NO bypass: relative path,
  `~/`, `@file://`, fenced block, after a role marker, `/proc/self/environ`, quoted, directory, symlink, line range. 3 new low,
  all FIXED: R2-01 the live smoke's cleanup now restores the provider even if the dummy-credential step fails, and
  running-locally.md says what to do if the run is killed before cleanup; R2-02 ai-claude-code-cli.md flag list names
  `--settings`; R2-03 test FactoryUndecryptableCredentialLogsWarningWithCodeOnlyAndFailsAuthentication (warning, error code
  only, no credential, AuthenticationFailed). Phase 6 closed after 2 cycles; review files merged.
- Phase 7 static (at caeeec7): build 0 warnings, format clean, Domain 2402 + Api 885 (19 skipped: 14 Ollama live + 5 Claude Code
  live); redocly lint valid, bundle + JSON fixture regenerated with no diff, 69 operations; web lint/typecheck/build green;
  llm-stub 30/30; fake CLI 18/18; raw-colour / arbitrary-value grep over added web/src lines since cbdaeba: 0.
- Phase 7 stack runs:
  - `down -v`, fresh e2e override stack (at caeeec7, rebuilt): **325 passed, 31 skipped, 1 failed**: smoke "wrong password shows
    an error" (the login rate limit: the helper waits out each 429 with Retry-After and can pass the 150 s test timeout; same
    flake in post-38 phase 7 and WS5b's run; not this batch). Rerun: 1 of 3 repeats failed again, then passed alone (1.0 min of
    rate-limit wait). Recorded as a known flake, not fixed (it is the auth limiter, out of scope).
  - Same stack + `--profile ai` (`E2E_AI=1`, `OLLAMA_MODEL=qwen2.5:3b`): **335 passed, 13 skipped, 1 failed**:
    `api-ai-provider.spec.ts` expected the GET property list of before this batch (no `credentialKind` / `maxUsdPerCall`), a
    stale assertion in a spec that only runs with `E2E_AI=1`. FIXED fbebe18 (list updated); the spec reran green (11 passed,
    1 skipped). No product defect.
  - Image sizes: api 349 -> 644 MB, worker 347 -> 642 MB (+295 MB each, the CLI binary), web 211 MB unchanged.
  - Teardown: `down -v` (e2e override), then `--profile ai down` without `-v`: only `taskpilot_taskpilot-ollama-data` remains
    (models kept); scratch probe image `taskpilot-ccprobe:scratch` removed; every worker worktree removed with `orca worktree rm`;
    every branch kept; nothing pushed.

## Final summary

Branch `feat/claude-code-provider` (from `main` @ cbdaeba), not pushed. Ready to merge into `main`.

**What works end to end (verified with the fake CLI on the stack):** the admin chooses "Claude Code (CLI)" in Admin, AI provider,
enters a model (`sonnet`, `opus`, `haiku` or a full name), a credential (subscription token from `claude setup-token`, or a
Console API key) and an optional max USD per call; the credential is encrypted before the domain and never returned; Test
connection runs the real client and answers "Connection OK (Claude Code CLI 2.1.339)." or a specific failure; analyst and
pipeline runs go through the CLI with the same prompts, schemas, validation, retries, budgets and cancellation, and the activity
shows model, tokens and the CLI's reported cost. Switching back to Ollama works; Ollama behaviour is unchanged.

**CLI pinned:** Claude Code **2.1.339**, native installer in a separate build stage, one binary at `/usr/local/bin/claude` in the
api and worker images, auto-update off. Probe: every C3 flag present (`--max-turns` hidden but accepted, `--setting-sources ""`
accepted); no-credential call -> exit 1, `is_error` true, `api_error` "no_credential", and `subtype` "success" (so the parser
never trusts `subtype`).

**Agents:** Claude Code for WS0, WS1, WS4, WS5b and both reviews; WS2, WS3, WS5a planned for Codex (probe passed) but Codex hit its
usage limit at the first turn (until 02/01/2027), so they ran on Claude Code (B6).

**Security fix found by review 1 (high):** the CLI expands `@<path>` in its input and sends the file to Anthropic even with no
tools (OAuth mode). Reproduced on Linux by the lead with a canary file; fixed with `CLAUDE_CODE_DISABLE_ATTACHMENTS=1` plus a
`--settings` rule denying every file read; review 2 tried 10 more variants with no bypass. ADR 0148 asks to re-run the canary probe
on every CLI upgrade.

**Live tests (per output contract, model `haiku`) and the G6 smoke (model `sonnet`):** written (`LiveClaudeCode` tests:
AnalystOutput, PlannerOutput, ImplementerOutput, ReviewerOutput, ConnectionProbe; `web/e2e/claude-code-live.spec.ts`: three analyst
samples of 3.6 and the Spoon-Knife pipeline sample) and **NOT RUN**: `TASKPILOT_CLAUDE_CODE_TOKEN` was not set. Their skip paths
were verified. The G6 comparison table (Claude vs the Ollama results of 3.6, 3.8 and post-38) is therefore empty; the Ollama side is
in `docs/orchestration/post-38-fixes/status.md` (live smokes 1 and 2).

**ADRs:** 0145 provider kind and configuration, 0146 child processes only through IProcessRunner (amends the "no Process.Start"
review rule; git still never executed; ADR 0009 unchanged), 0147 provider-reported cost, 0148 invocation and isolation (+ R1-01
amendment), 0149 output and error mapping, 0150 admin backend, 0151 CLI in the images, 0152 admin form, 0153 fake CLI for E2E.

**DECISIONs:** B1-B6, M1-M3, W1 and the accepted worker decisions above; the main ones: cost plumbing through the run (B4, ADR 0147);
fixtures not from a live probe for success (B3); Codex workstreams moved to Claude Code (B6); a fixed test-only secrets key in the
e2e override (W1); `MaxOutputTokens` / `Temperature` not enforced by the CLI; the credential is kept on update only for the same
kind and credential kind (ADR 0150); specific run reasons for the three new errors (lead, after WS5b).

**Test counts, before -> after:** Domain 2358 -> 2402; Api 817 (14 skipped) -> 885 (19 skipped: + 5 Claude Code live); llm-stub
30 -> 30; fake CLI 0 -> 18; Playwright e2e override 305 / 27 / 1 (post-38) -> 325 passed / 31 skipped / 1 known flake; `--profile
ai` 324 / 9 / 0 -> 335 / 13 / 1 stale assertion fixed and rerun green. Operations 69 (unchanged). Build 0 warnings, format clean.

**Deviations from the TFG report:**
- Table 1 module 5 and Table 2 "AI integration" row: the commercial provider is reached through the Claude Code CLI in headless
  mode (a child process in the api and worker), not through the Anthropic API SDK; the direct API adapter (`Commercial`) is still
  "phase 2".
- Section 1.3 privacy: while this provider is active, task text, comments, memory and repository context are sent to Anthropic;
  the admin form says so, and the provider stays installation-wide (admin only).

**For Pablo to review afterwards:**
- Set `Secrets__EncryptionKey` in your `.env` before using this provider (your `.env` has none: api and worker would use different
  ephemeral keys and every agent run would fail with "The AI provider rejected the credential.").
- Run the live tests and the G6 smoke with a credential: `TASKPILOT_CLAUDE_CODE_TOKEN` (+ `TASKPILOT_CLAUDE_CODE_CREDENTIAL=oauth|
  apikey`), commands in `docs/dev/running-locally.md`; the smoke needs `E2E_CLAUDE_CODE_LIVE=1` and a stack without the e2e
  override. Check that a subscription token fits Anthropic's terms; use a Console API key for an installation that serves others.
- `--max-turns` stays 3 (minimum not measured without a credential); the fake's `cc-budget` error shape is an assumption.
- The images grew by about 295 MB each.
- Known flake: smoke "wrong password" vs the login rate limit.
- Branches to merge: `feat/claude-code-provider` into `main` (not pushed).
