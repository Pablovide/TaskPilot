# Analyst agent orchestration status (task 3.6)

Lead: Claude Code on `feat/analyst-agent`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked,
every open point is a DECISION line below. Contract: `contract.md` (R1-R12 verbatim + lead amendments C1-C20).

## Environment

| Item | State |
|---|---|
| Base | `feat/analyst-agent` from `main` @ 5a6052c (3.5b merged, PR #15) (C2) |
| Baseline backend | `dotnet build TaskPilot.slnx -c Release` 0 warnings 0 errors; `dotnet format --verify-no-changes` clean; `dotnet test` 1693 Domain + 739 Api passed, 14 skipped (live/opt-in) = 2432 passed |
| Baseline web | `lint`, `typecheck`, `build` pass |
| Baseline Playwright | not rerun in phase 1 (P2): 3.5b phase 7 on the same code: without `ai` 201 passed, 21 skipped, 0 failed; with `--profile ai` NOT RUN in 3.5b (host memory), last green 3.5a: 203 / 1 / 0 |
| Operations | 52 of 66 implemented (coverage.md); the eight 3.6 operations answer 501 |
| Orca CLI | 1.4.261 |
| Docker | CLI/server 20.10.22 |
| Ollama | image `ollama/ollama:0.40.18` present; volume `taskpilot_taskpilot-ollama-data` holds `qwen2.5:0.5b` (OLLAMA_TEST_MODEL) and `qwen2.5:3b` (OLLAMA_MODEL, pulled in phase 1) |
| Toolchain | .NET SDK 10.0.301, codex-cli 0.161.0 |
| Codex | probe OK: codex-cli 0.161.0, approval `never`, sandbox `danger-full-access`, .NET 10.0.301, Release build 0 warnings 0 errors, commit a2adc8b on its scratch branch with the configured identity, no attribution (P3) |
| Figma MCP | checked by WS4 |

## Agents

| Worker | Agent | Why |
|---|---|---|
| WS0 Foundation | Claude Code | Claude-only in the prompt; critical path |
| WS1 Runtime | Claude Code | Claude-only in the prompt |
| WS2 Analyst | Claude Code | Claude-only in the prompt |
| WS3 Agents API | Codex | "Claude Code or Codex" and the probe passed; every test listed by name in the brief (3.5b lesson) (C20) |
| WS4 Web | Claude Code | Claude-only (Figma MCP) |
| WS5a LLM stub | Codex | "Claude Code or Codex" for the stub; tests listed by name (C20) |
| WS5b E2E specs | Claude Code | Claude-only in the prompt |
| review | Claude Code | prompt: Claude Code reviewer with Figma MCP |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, Codex probe, Ollama models, contract, status, briefs) | done |
| 2 | Dispatch WS0; integrate; migration (R5/R8 fields, indexes); db/init; checks | done: WS0 merged f8e2694; migration `AnalystRuntime` (M1) |
| 3 | Dispatch WS1-WS4 + WS5a in parallel; integrate WS1, WS2, WS3, WS5a, WS4 | done: WS1 + WS2 7b94a0a, WS3 86d3e53, WS5a 4388295, WS4 9767d02 (M3-M5) |
| 4 | Lead changes (ADR index, coverage.md, parity, overview.md, SDK and logging greps) | done: da7915b (M6) |
| 5 | Dispatch WS5b against the e2e stack; integrate | done: WS5b merged 4669581; two defects fixed by the lead 4cd5695 (M7) |
| 6 | Cross-review (max 2 cycles) | review 1 merged (15 findings: 2 high, 4 med, 9 low); fixes merged 5ac1c7e (M9); review 2 merged (0 high, 1 med, 3 nit), all addressed by the lead (M10) |
| 7 | Verification + final summary | done (M11, final summary below) |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| codex-probe | Codex | task_3869075c648c | ctx_b650ec70dad8 | `~/orca/workspaces/TaskPilot/analyst-codex-probe` (removed after the probe; run_abd04012c1e4) |
| 0 | Claude Code | task_b27ca05ae760 | ctx_e03b2485e2d5 | `~/orca/workspaces/TaskPilot/feat-analyst-agent-ws0` (from cdbb311) |
| 1 | Claude Code | task_38912f5cce5d | ctx_9ec883286a27 | `~/orca/workspaces/TaskPilot/feat-analyst-agent-ws1` (from 35c865e) |
| 2 | Claude Code | task_0e7554e58022 | ctx_d9cf6bfa6acd | `~/orca/workspaces/TaskPilot/feat-analyst-agent-ws2` (from 35c865e) |
| 3 | Codex | task_0ed893885eb1 | ctx_571174079cd8 | `~/orca/workspaces/TaskPilot/feat-analyst-agent-ws3` (from 35c865e) |
| 4 | Claude Code | task_2ed27b8fad76 | ctx_6eb093009593 | `~/orca/workspaces/TaskPilot/feat-analyst-agent-ws4` (from 35c865e) |
| 3 (send-back) | Codex | task_78cae8ec8461 | ctx_204c1a91feeb | same worktree (follow-up of ctx_571174079cd8) |
| 5b | Claude Code | task_1ffb2aed2daa | ctx_c809b0b23a4e | `~/orca/workspaces/TaskPilot/feat-analyst-agent-ws5b` (from 5f50e31) |
| review1 | Claude Code | task_9fd725283184 | ctx_911c8eb18f74 | `~/orca/workspaces/TaskPilot/feat-analyst-agent-review1` (from b4c63b7; e2e stack running) |
| review1-fix | Claude Code | task_b5e19318e597 | ctx_147b2f6127f1 | `~/orca/workspaces/TaskPilot/feat-analyst-agent-review1-fix` (from 24e8567) |
| review2 | Claude Code | task_610d3311013d | ctx_f2f1c20b7925 | `~/orca/workspaces/TaskPilot/feat-analyst-agent-review2` (from ae23c77; scope `d014cda..5ac1c7e`) |
| 5a | Codex | task_7c5efdf02379 | ctx_214560bdd3e9 | `~/orca/workspaces/TaskPilot/feat-analyst-agent-ws5a` (from 35c865e) |

## DECISION lines (lead)

- DECISION P1 (base): 3.5b is merged into `main` (5a6052c), so the branch starts from `main` as the prompt says (C2).
- DECISION P2 (Playwright baseline): not rerun in phase 1. The code under test equals 3.5b phase 7 plus two test-only commits on
  `main` (8e3b928, 0c40a40); the full suite runs in phases 5 and 7 anyway, and the `ai` run is the heaviest on this host (3.5b L3:
  killed for low memory). Rejected: a full double run now (time + memory for no new information).
- DECISION P3 (Codex probe): passed (Environment). The probe's worktree is removed with `orca worktree rm`; its branch (one probe
  commit, not merged) is kept: deleting it needs `-D` and section 0 forbids forcing anything.
- DECISION P4 (agents): WS3 and WS5a to Codex (C20); the rest Claude Code as the prompt fixes.
- Contract amendments C1-C20: see contract.md (escalation kind reuse, fixed reasons, cancellation request, domain shapes, runtime
  abstractions, options, rounds-left rule, unanswered-questions 409, provider-not-configured 409, race mapping, availability on the
  round list, answer response, contract fields, comment copy, live seed, e2e override, agents).
- DECISION M1 (phase 2): WS0 merged (f8e2694; Domain 1807 + Api 745 passed, 14 skipped; redocly 0/0, bundle without diff). Migration
  `AnalystRuntime` generated by the lead (CA1861 fixed with a static column array, as InitialCreate does); `db/init/010-schema.sql`
  regenerated idempotent (BOM/CRLF stripped); ADR index rows 0113-0115. The filtered unique index uses `[Status] IN (0, 1)`
  (Queued = 0, Running = 1, stored as int). Build 0 warnings, format clean, tests green.
- DECISION M2 (phase 3, logging): WS3 found that Domain.Impl has no logging reference; WS1 needs per-call Information logs (R6) in
  the same project. Adding `Microsoft.Extensions.Logging.Abstractions` to Domain.Impl was refused by the host's safety policy
  (section 0: no package added). Instead the lead added the port `IAgentRunLog` (Domain.Contracts/Agents/Runs) implemented by
  `LoggerAgentRunLog` (Infrastructure, ILogger, Detail only at Debug in Development) and registered in `AddAi` (41a91c1). WS1, WS2,
  WS3 told to merge it. Rejected: `System.Diagnostics.Trace` (WS3's stopgap: unstructured, not in the host logs).
- Finding W1 (WS3, Codex, first pass d9f6d14): the eight actions were implemented but none of the 43 tests the brief lists by name,
  and `dotnet test` failed (dependency convention, ProjectAccessCoverage). Same pattern as 3.5b WS1. Sent back (follow-up dispatch
  ctx_204c1a91feeb) with ownership of `ProjectAccessCoverage.cs` and the convention-test allowance granted, and the Api binding of
  `AnalystOptions`.
- WS5a (Codex) done: ab8ccd4, 11 named stub tests green, compose override valid, stub healthy (waits for integration order).
  `node --test <dir>` fails on Node 26 (directory treated as a module): run the file path.
- WS4 done: a039d65 (Figma MCP run for 2:257; 15:293 / 8:292 from the PNGs). Requests: `TaskCard.activeRun` on the board read model
  and tasks.yaml (lead, at integration), ADR index row 0121.
- DECISION M3 (phase 3, WS1 + WS2 integration, 7b94a0a): WS1 (2b4461a; Domain 1889 + Api 745) and WS2 (Domain 1865 + Api 745)
  merged. Conflicts in `DependencyConventionTests` (kept both allowances: runtime -> Tasks, analyst -> Tasks, Projects; activity ->
  Agents with both comments) and `ActivityHandlerScanTests` (WS1's agent-run list kept, WS2's check rewritten as
  `RefinementRoundEvaluatedHasItsActivityHandler`). Lead wiring: `EmbeddedResource Agents\**\Prompts\*.md` in Domain.Impl;
  Worker `AddAgentWorker` + `AddAnalystAgent(bound options)` + `AddPromptTemplates`. The golden prompt test now renders with the
  real `PromptBuilder` and the embedded template (WS2 had a double); the example file changed only in blank lines between sections,
  the reserved empty `memory` section and the trusted `limits` heading. Checked: the executor discards the handler's staged effects
  on every non-success path (`FinishAsync`), and the helper commits each attempt's usage with `CancellationToken.None`. ADR index rows
  0116-0119. Build 0 warnings, format clean, Domain 1948 + Api 745 passed (14 skipped).
- WS3 second pass (Codex, 0e85a0d): all 32 + 11 named tests present (spot-checked by name), build/format/test green. Merged 86d3e53
  (conflict in `DependencyConventionTests`: kept all allowances). WS3 wrote no ADR 0120: the lead wrote it at integration from the
  WS3 report and code (Finding W2, same Codex pattern: the brief's deliverables beyond code are skipped unless checked).
- DECISION M4 (WS4 integration, 9767d02): the board card field WS4 requested is served: `TaskCard.activeRun {id, kind, status} |
  null` (tasks.yaml + `BoardActiveRun` schema, bundle and fixture regenerated, lint 0/0), filled by one extra query in
  `BoardReadStore` (never per card). The Tasks read model carries kind/status as strings because the Tasks module may not reference
  Agents (dependency convention); the Api DTO parses them back to the enums. Rejected: a client-side per-card `GetAgentRun` (N+1).
- DECISION M5 (operation count): 60 of 66 implemented, not the 57 the prompt expected (52 + 8; the 57 assumed 49 before 3.6). The six
  still 501: checkpoints and summaries (3.7), proposal and approval (3.8).
- DECISION M6 (phase 4, da7915b): docs per R10 (ai-layer runtime section, messaging sweep/heartbeat BUILT, agent-run cancel +
  heartbeat, refinement-round gaps closed or restated, task-status rows 3-4, overview, architecture index); `Agents__*` defaults in
  compose (Api: `Agents__Analyst__MaxRounds`; Worker: all) and commented in `.env.example`; the e2e override (WS5a's file, edited by
  the lead) adds worker heartbeat 5 s, sweep interval 5 s, queued 15 s, heartbeat timeout 20 s for the restart test. Greps: no
  Microsoft.Extensions.AI / OllamaSharp / LibGit2Sharp in the Domain projects; the runtime's Information/Warning lines carry codes and
  counts only (prompts and outputs go only to `IAgentRunLog.Detail`, Debug in Development). Parity tests green (authorization and
  runtime-vs-contract are part of Api.Tests). Domain 1980 + Api 756 passed, 14 skipped.
- WS5b (Claude Code, e87218b; stopped once at the session limit and once ended its turn during the suite, resumed with `send`):
  api-analyst.spec.ts (13) and analyst-ui.spec.ts (5), four screenshots, ADR 0122 spec part. Whole suite on the e2e stack: 234
  passed, 1 failed (smoke login rate-limit flake, 4/4 on rerun), 23 skipped. Live smoke not run (needs profile `ai`: phase 7).
- DECISION M7 (phase 5, 4cd5695): the two defects WS5b found, fixed by the lead.
  (1) Worker: every re-evaluation of an Open round (NeedsAnotherRound or Ready) ended Failed "The run failed unexpectedly." Root
  cause, found with a Debug log of the full exception (added to `AgentRunConsumer` at Debug only): `AnalystRunHandler` evaluated a
  round read by `GetByTaskAsync` (AsNoTracking), so the attached round had no row version and EF saved `UPDATE RefinementRounds ...
  WHERE Version IS NULL` -> no row -> PreconditionFailed. Fix: the open round is read tracked (`GetLatestOpenByTaskAsync`). The
  unit fakes do not model tracking or row versions, which is why WS2's tests passed; the E2E is the regression test (max rounds,
  ask2 re-evaluation). The API services already read tracked rounds (checked).
  (2) Stub: `[stub:ask2]` counted the "Answer:" lines of the analyst.v1 few-shots in the system text. It now reads only the user
  messages' `previous-rounds` section and counts answered `Answer n:` lines; its test uses the real prompt shape and a new test
  `ChatAsk2IgnoresAnswersOutsideThePreviousRoundsSection` (12/12).
  The three `test.fail` markers are gone and the max-rounds UI test runs the real path (no `page.route`). Analyst specs: 17 passed,
  1 skipped (no-provider case: a provider is configured by then; needs a fresh volume ordering, see WS5b report). Build 0 warnings,
  format clean, Domain 1980 + Api 756 passed.
- DECISION M8 (phase 6, review 1): 15 findings (review1.md). Fix all except: R1-08 (sweeper re-publishing a waiting Queued run every
  sweep: acked no-ops, documented), R1-09 (duration = last attempt: documented, no column), R1-14 (board "n questions" chip: deferred,
  needs a board field). R1-01/02 (high): effects applied on fresh tracked state after the call with up to 3 re-applies, never a second
  model call; a block or move during the call takes the R8 promotion-failure branch. R1-03: new reason "The project is archived.".
  R1-04/05: run-only usage commit and a proposal on `Succeeded` (keep the executor closed for 3.8). R1-06: detached `UpdateAsync`
  throws, fakes get the same guard. Fix brief: review1-fix-brief.md (one Claude Code worker, lead runs the E2E after merge).
- DECISION M9 (review 1 fixes merged, 5ac1c7e): 13 fixed in code and docs, R1-08 accepted, R1-14 deferred (ADR 0121). Validated output
  is applied by the executor on fresh tracked state through the new `IAgentRunEffects` seam, re-applied up to 3 times on conflict,
  never a second model call; side-scope usage commits; proposal on `Succeeded`; reason "The project is archived."; one
  promotion-failure entry; detached-update guards in the three repositories and EF-like fakes. Fix worker: Domain 2006 + Api 760.
  Lead after merge: stack rebuilt (e2e override), analyst specs 20 passed, 1 skipped (no-provider case), including the three new
  tests (comment / block / archive during `[stub:slow]`). Review 2 dispatched (last cycle) on the fix diff, because the seam is new.
- DECISION M10 (review 2, bf29dfa; last cycle): every R1 finding confirmed fixed (R1-01/02/03/11/13 live), re-apply loop bounded and
  idempotent, cancellation discards everything, no API path hits the detached guard. R2-01 (med, 3.8 only): the documented 3.8 plan
  (replay `RecordStage` in the success effects) would lose resume, stage escalations and per-stage usage; corrected in ADR 0115,
  ai-layer.md and `AgentRunApplyContext`: 3.8 adds a side-scope `RecordStageAsync` commit, the one runtime addition it still needs
  (no code now: the Analyst has no stages). R2-02: "not applied: the task had already left Backlog" wording + analyst.md row.
  R2-03: activity.md row 7 filled. R2-04: no Reply on agent comments while the rounds load. No third review cycle (the prompt allows
  two).
- DECISION M11 (phase 7): verification on `feat/analyst-agent` (table below). Two environment findings, neither a 3.6 defect:
  L1, the first full run used the default login limit (10/min) and the smoke login test timed out; the e2e runs need
  `RateLimiting__Login__PermitLimit=200` and `RateLimiting__Refresh__PermitLimit=600` (as in 3.5b), rerun green. L2, the first
  `--profile ai` start reused the phase 1 Ollama containers attached to a network `down -v` had removed ("network not found"):
  removed `taskpilot-ollama-1` / `taskpilot-ollama-pull-1` (this project's), started again, green.

## Final summary (task 3.6)

**What works.** On a Backlog task a member asks the analyst ("Ask analyst", or `POST /tasks/{id}/analyst-runs`, 202). The Api runs
the pre-checks in the C11 order (archived project, provider configured, rounds left, open round answered, Backlog and not blocked,
no active run; the filtered unique index decides races: `Agents.RunAlreadyActive`), queues the run with the budget copied from
`MaxTokensPerRun`, commits and publishes after commit. The Worker's `AgentRunExecutor` admits the delivery (attempt check), commits
`Start`, writes a heartbeat, and runs the `AnalystRunHandler` under the run timeout, the host stop and a cancellation watcher. The
handler builds the prompt from `analyst.v1` (embedded, versioned) and delimited, escaped sections (task, conversation, previous
rounds, repository context when the project has a synced repository, an empty reserved `memory`), and makes one structured call
through the `StructuredCallHelper` (2 retries on invalid output with the violation appended, 2 s / 8 s backoff for an unavailable
provider, per-attempt usage committed in a side scope, budget checked before every call with repository then conversation
shrinking). The validated output is applied by the executor on fresh tracked state (`IAgentRunEffects`, re-applied up to 3 times on
a human write, never a second model call): questions become agent comments ("Question i/m: ...") linked to a round with the proposed
score and rationale, or a ready verdict evaluates the round and promotes the task to ToDo with the score in the same commit; a block
or move during the call keeps the round Ready and records one "promotion failed" entry; the third round still not ready posts
"Refinement needs a human decision". Humans answer in the task detail's checklist; the last answer re-queues the analyst
automatically (the only automatic trigger). Runs are cancellable (Queued at once, Running cooperatively within 2 s), recovered by the
`AgentRunSweeper` after a Worker crash (re-publish / interrupt, attempt 2), and traced in the timeline (queued, started, finished
with model, tokens, cost 0 for Ollama and duration, refinement evaluated). The board card shows "Analysing…" / "Queued" from
`TaskCard.activeRun`. 60 of 66 operations are implemented.

**Agents and probe.** Codex probe passed (codex-cli 0.161.0, approval `never`, sandbox `danger-full-access`). Codex: WS3 (agents API;
first pass without the 43 named tests and with failing convention tests, sent back once, then complete; it skipped ADR 0120, written
by the lead) and WS5a (LLM stub; one defect found later by WS5b and fixed by the lead). Claude Code: WS0, WS1, WS2, WS4, WS5b (stopped
once at the session limit, resumed), review 1, review 1 fixes, review 2.

**Runtime contract for 3.7 / 3.8** (ADR 0115 + amendments, ai-layer.md "Agent runtime"). `IAgentRunHandler { Kind;
ExecuteAsync(AgentRunContext, ct) -> AgentRunOutcome }`; handlers never save, they return `Succeeded(ChangeProposal?, IAgentRunEffects?)`,
`Failed(reason)`, `Escalated(kind, reason)` or `Cancelled`. `AgentRunContext` gives the run, task, project, provider config,
`IPromptBuilder` (`CreatePlan(template, sections, schema, maxOutput, temperature)`) and `IStructuredCallHelper.CallAsync<T>(run, plan,
validate, ct)`. 3.7 fills the `memory` section (`PromptSection("memory", text, budget, shrinkOrder, IsUntrusted: true)`) from its
handler's section list: no builder, helper or executor change. 3.8 registers `PipelineRunHandler` (Kind = Pipeline); the executor
already passes the proposal to `Succeed`; the one runtime addition 3.8 still needs is a side-scope per-stage commit
(`RecordStageAsync` on `AgentRunContext`) so resume, stage escalations and per-stage usage survive (review 2 R2-01).

**Live smoke** (`--profile ai`, Ollama `qwen2.5:3b` on CPU, one run each, `E2E_ANALYST_LIVE=1`; observations for goal G6, not a gate).

| Sample task | Outcome | Questions | Score | Tokens | Latency | Run attempts / retries |
|---|---|---|---|---|---|---|
| vague ("improve notifications") | Succeeded, not ready | 1 ("What specific improvements are needed for notifications?") | 3 | 1,126 | 18.3 s | 1 / none (tokens of one call) |
| medium (daily email digest settings) | Succeeded, not ready | 3 (current settings, location in the UI, frequency vs time) | 3 | 1,204 | 10.2 s | 1 / none |
| clear (daily digest with acceptance criteria) | Succeeded, not ready | 2 (whose tasks, settings UI) | 2 | 1,212 | 8.2 s | 1 / none |

The 3B local model asks reasonable questions but did not declare the clear task ready, and its scores barely separate the three;
the validation, dedupe and Fibonacci rules held (no invalid output, no retry). A larger or commercial model (3.5a phase 2) is the
lever for G6, not the runtime.

**Verification on `feat/analyst-agent` (03/12/2026).**

| Check | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| `dotnet test -c Release` | 2006 Domain + 760 Api passed, 14 opt-in skipped (baseline 1693 + 739 = 2432; now 2766) |
| redocly lint / bundle | valid; re-bundling changes neither the YAML bundle nor the JSON fixture |
| web `lint` / `typecheck` / `build`, raw-colour / arbitrary-value grep over `web/src` | pass / 0 hits |
| LLM stub tests (`node --test e2e/fixtures/llm-stub/server.test.mjs`) | 12/12 |
| `down -v` + `up --build` with `docker-compose.e2e.yml` (no profile `ai`) | all services healthy (web, api, worker, sqlserver, rabbitmq, llm-stub) |
| Playwright, whole suite, no profile `ai` (e2e limits 200/600) | 238 passed, 23 skipped (AI specs, address-filter cases, live analyst, no-provider case), 0 failed, 4.3 min (baseline 201 / 21) |
| Analyst specs alone (api-analyst + analyst-ui) | 20 passed, 1 skipped (no-provider case: needs an unconfigured provider, see WS5b report) |
| Playwright, whole suite, `--profile ai` + `E2E_AI=1` | 256 passed, 5 skipped, 0 failed, 5.5 min (first time green with the `ai` profile since 3.5a; 3.5b's run was NOT RUN for memory) |
| Live analyst smoke (`qwen2.5:3b`) | 3/3 Succeeded (table above) |
| Domain projects free of Microsoft.Extensions.AI / OllamaSharp / LibGit2Sharp; no prompt or output above Debug | grep clean; `IAgentRunLog.Detail` only at Debug in Development |
| `docker compose down -v` | done; only `taskpilot_taskpilot-ollama-data` (model cache) kept |

**New ADRs.** 0113-0122 (indexed). 0120 written by the lead.

**Deviations.** From the prompt: `EscalationKind.TokenBudget` reused instead of a new `TokenBudgetExceeded` (C3); cancellation
error `Agents.RunNotActive` replaces the contract's `Agents.InvalidTransition` (C5); an extra 409 `Refinement.QuestionsUnanswered`
(C11); analyst availability on the round list instead of a new operation (C14); final invalid output escalates `Blocked` (an
Analyst run has no stage) (C4); 60 implemented operations instead of the expected 57 (M5); logging through the `IAgentRunLog` port
because no package may be added to Domain.Impl (M2); duration = last attempt (R1-09). From the wireframes (Figma 2:257 / 15:293):
answers through an inline checklist instead of threaded replies (question comments have no Reply, they link to the answer box),
"Analysing…" spelling, the Backlog card "n questions" chip deferred (R1-14). TFG report: not in this repository, so Table 1
(modules 7 and 10), goal G3 and section 1.3 could not be compared line by line; what they should reflect: module 7 (analyst) is
built with refinement rounds, score proposal and automatic Backlog -> ToDo promotion; module 10 (agent runtime / traceability) is
built with bounded runs (rounds, tokens, time, retries), cancellation, crash recovery and per-run metrics (tokens, time, model, cost)
queryable from SQL (activity.md G6 query); section 1.3 holds: agents run only on explicit user action, the sole automatic trigger is
the re-evaluation that follows a human answering the last question; repository text and task text reach the model only as delimited
data, and with Ollama nothing leaves the machine.

**For Pablo to review afterwards.** PR from `feat/analyst-agent` (52 commits on `main`, nothing pushed); CI's e2e job needs
`docker-compose.e2e.yml` (llm-stub) and the raised rate limits for the analyst specs; the no-provider 409 case only runs on a stack
whose provider was never configured; the live model quality (table above) is the open G6 question; multi-Worker deployments need a
distributed lock for the sweeper (documented); the local `.env` still lacks `Secrets__EncryptionKey` (3.5a L1); leftover volumes
`feat-git-repositories-ws4_*` and the probe branches `Pablovide/git-repos-codex-probe` / the 3.6 probe branch (deleting needs `-D`);
the Orca worker chats of this run are still open.
