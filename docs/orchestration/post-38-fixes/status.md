# Post-3.8 fixes orchestration status (task detail, transitions, hand-over, agent retries)

Lead: Claude Code on `feat/post-38-fixes`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked,
every open point is a DECISION line below. Contract: `contract.md` (F1-F10 verbatim + lead amendments C1-C24). Shared worker
rules: `shared-rules.md` (section 0 + shared rules, part of every brief).

## Environment

| Item | State |
|---|---|
| Base | `feat/post-38-fixes` from `main` @ cd4b7a1 (`feat/agent-pipeline` merged as PR #17) (C1) |
| Baseline backend | `dotnet build TaskPilot.slnx -c Release` 0 warnings 0 errors; `dotnet format --verify-no-changes` clean; `dotnet test` 2216 Domain + 794 Api passed, 14 skipped |
| Baseline web | `lint`, `typecheck`, `build` pass; stub `node --test e2e/fixtures/llm-stub/server.test.mjs` 24/24 (the directory form fails on Windows) |
| Baseline Playwright | not rerun in phase 1 (DECISION B1): 3.8 phase 7 on the same code: e2e override 263/23/1 flaky; `--profile ai` 264/24/0 |
| Operations | 64 of 67 implemented; this batch adds RemoveAttachment and RetryAgentRun (69) (C20) |
| Orca CLI | 1.4.261 |
| Docker | 20.10.22 (daemon running) |
| Ollama | image `ollama/ollama:0.40.18`; volume `taskpilot_taskpilot-ollama-data` holds `qwen2.5:0.5b` and `qwen2.5:3b` |
| Toolchain | .NET SDK 10.0.301, codex-cli 0.161.0 |
| Codex | probe OK: codex-cli 0.161.0, approval `never`, sandbox `danger-full-access`, .NET 10.0.301, Release build 0/0, commit ddd447c on its scratch branch with the configured identity, no attribution |
| F8 fixture | `octocat/Spoon-Knife` reachable (HEAD d0dd1f6), github.com in the e2e allow-list (C17) |
| Figma MCP | checked by WS4 |

## Agents

| Worker | Agent | Why |
|---|---|---|
| WS0 Foundation | Claude Code | Claude-only in the prompt; critical path |
| WS1 F6 + analyst retry | Claude Code | Claude-only |
| WS2 F8 + pipeline retry | Claude Code | Claude-only |
| WS3 Task API | Codex | "Claude Code or Codex", probe passed; tests and ADR listed by name |
| WS4 Web | Claude Code | Claude-only (Figma MCP) |
| WS5a LLM stub | Codex | "Claude Code or Codex" for the stub; tests listed by name |
| WS5b E2E specs | Claude Code | Claude-only |
| review | Claude Code | read-only reviewer |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, Codex probe, Ollama models, fixture repo, contract, status, briefs) | done |
| 2 | Dispatch WS0; lead reproduces F6/F8 live meanwhile; integrate; migrations; db/init; checks | done: F6 + F8 REPRODUCED (d4f7eb0); WS0 merged a7d8d14; migration `PostFixes` + config + ADR rows 5a437af (M1) |
| 3 | Dispatch WS1-WS4 + WS5a; integrate WS1, WS2, WS3, WS5a, WS4 | done: WS1 312a5d6, WS2 c64bba4, WS3 89905a0, WS5a, WS4, web fix c4ede4a (M2-M5) |
| 4 | Lead changes (ADR index, coverage, parity, docs greps) | done (M6) |
| 5 | WS5b specs against the e2e stack; live smoke | done: WS5b merged (M7 note), live smoke S/M/L all Succeeded |
| 6 | Cross-review (max 2 cycles) | done: review 1 (2 high, 7 low) and review 2 (4 low): 12 fixed, 1 accepted (R2-02) |
| 7 | Verification + final summary | done (summary below) |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| codex-probe | Codex | task_f6f516921bb4 | ctx_743a638c878c | `~/orca/workspaces/TaskPilot/post38-codex-probe` (removed after the probe; run_abd04012c1e4) |
| 0 | Claude Code | task_3afe947291f8 | ctx_a255394df09f | `~/orca/workspaces/TaskPilot/feat-post-38-fixes-ws0` (from 128a19c) |
| 1 | Claude Code | task_3642a6c650a4 | ctx_eb019764cfd1 | `~/orca/workspaces/TaskPilot/feat-post-38-fixes-ws1` (from c4cfe2a) |
| 2 | Claude Code | task_2bd693f4619f | ctx_77fcc57041c3 | `~/orca/workspaces/TaskPilot/feat-post-38-fixes-ws2` (from c4cfe2a) |
| 3 | Codex | task_273fe0ab9c86 | ctx_070ffe644bcb | `~/orca/workspaces/TaskPilot/feat-post-38-fixes-ws3` (from c4cfe2a) |
| 4 | Claude Code | task_514c296b2cd9 | ctx_6ab18b61f247 | `~/orca/workspaces/TaskPilot/feat-post-38-fixes-ws4` (from c4cfe2a) |
| 3 (send-back) | Codex | task_b98c63e72ab4 | ctx_51dd9f23cda1 | same worktree (follow-up of ctx_070ffe644bcb) |
| 5b | Claude Code | task_945eb3d02b50 | ctx_3c80c7dc0f79 | `~/orca/workspaces/TaskPilot/feat-post-38-fixes-ws5b` (from d3a3034; e2e stack running) |
| 5a | Codex | task_f9ec072e5ecb | ctx_141b68b72eea | `~/orca/workspaces/TaskPilot/feat-post-38-fixes-ws5a` (from c4cfe2a) |
| review 1 | Claude Code | task_5953c9e96f5e | ctx_aeef6468f5f8 | `~/orca/workspaces/TaskPilot/feat-post-38-fixes-review1` (from 0bf610b; removed) |
| review 2 | Claude Code | task_9785b3788f18 | ctx_38305ee8e951 | `~/orca/workspaces/TaskPilot/feat-post-38-fixes-review2` (from 53acebb; removed) |

## DECISION lines (lead)

- DECISION B1 (Playwright baseline): not rerun in phase 1. `main` @ cd4b7a1 is the 3.8 phase-7 code merged; the full suite runs
  in phases 5 and 7. Rejected: a full double run now (time box 13/12, host memory).
- DECISION B2 (probe): passed; its worktree removed with `orca worktree rm`; its branch (one probe commit, not merged) kept
  (deleting it needs `-D`; section 0 forbids forcing).
- DECISION B3 (agents): WS3 and WS5a to Codex; the rest Claude Code as the prompt fixes.
- DECISION B4 (reproduction ownership): one Docker stack cannot serve parallel workers that need different AI providers on the
  same ports. The lead reproduces F6 (stub) and F8 (`--profile ai`, Ollama) live during phase 2 while WS0 works (those paths are
  unchanged by WS0) and writes `lead-repro-f6.md` / `lead-repro-f8.md`; WS1 and WS2 prove their fixes with regression unit tests
  and may use the running stack (WS2 owns the provider config during phase 3). Rejected: per-worker stacks (fixed host ports,
  memory).
- Contract amendments C1-C24: see contract.md (base, transition table, PromoteManually score, move refusal order, attachment
  lifecycle and cleanup age, optional note, block author, run trigger, analyst retry caps and supersede, pipeline retry order,
  F6 guards, ReplaceFile, tolerant matching, retry feedback, failureDetail, timeouts, Spoon-Knife fixture, errors, activity
  types, operation count, ownership split, web key, stub scenarios, docs sweep).
- F6 REPRODUCED (lead-repro-f6.md): the analyst effects commit a round on fresh state without re-checking Backlog; a human who
  promotes/starts the task during the model call (typically right after answering the last question, which re-queues the analyst)
  gets a new question round on a ToDo/Doing task. SQL timeline: run started 33.576 (Backlog), Doing 33.653, round 2 committed
  33.692. Reproduced with the stub (S1, S2, S4) and live with Ollama. C11 amended: the commit-time check is about Backlog; a block
  during the call keeps the 3.6 R1-02 behaviour (round stored, promotion fails). Rejected: also cancelling on block (churns a
  tested 3.6 decision outside F6).
- F8 REPRODUCED (lead-repro-f8.md): "stopped" = Escalated Blocked "The model output was invalid after 3 attempts.", task left in
  Doing, flagged blocked, agent kept, stage list showing only `Planner: Pass`. qwen2.5:3b on Spoon-Knife: S passed, M and L
  escalated (M passed on a Debug rerun: nondeterministic). Debug log: the model writes a `modify` whose `search` is the text it wants
  to add; the feedback "edit 2 (styles.css): the search text was not found" gives no hint. No timeouts (max 63 s per call), no
  stuck runs, budgets far from limits. Fix order (a)/(b) per C12-C15; C16 changes no budget value.
- DECISION M0 (stack): the first `up` failed in db-init (login to the freshly created database before it was online, existing
  volume); a second `up -d` succeeded. Not a product defect; recorded for phase 7. The Debug rerun used a temporary compose
  override on the Worker only (scratchpad), removed afterwards.
- DECISION M1 (WS0 integration, a7d8d14 + 5a437af): WS0 (Claude Code, 2e5c2ba) merged without conflict; every named test present
  (lead-checked by name), ADRs 0135-0138. Accepted DECISIONs: `BlockedByAgent bit NULL` (EF optional complex type; C7's not-null
  rejected) with a backfill `UPDATE ... SET BlockedByAgent = 0 WHERE BlockedText IS NOT NULL` wrapped in `EXEC(N'...')` so the
  idempotent script compiles on an existing database (ALTER and UPDATE share a batch); `AgentRun.FailureDetail` column added by
  WS0; `RefinementRound.Create` signature; `MaxManualRounds` upper bound 50; lowercase `mode` values. Migration `PostFixes`
  generated with `dotnet dnx dotnet-ef@10.0.13` (no package added), db/init regenerated (BOM/CRLF stripped) and applied to the
  running stack's existing database (exit 0, no blocked row left NULL). Config keys `Agents__Analyst__MaxManualRounds`,
  `Agents__Pipeline__WholeFileMaxBytes`, `Agents__Pipeline__ImplementerTimeoutSeconds` in compose, `.env.example`,
  running-locally.md. ADR index rows 0135-0138; 0016 Superseded by 0135; 0040 and 0069 rows note the amended parts. Build 0
  warnings, format clean, Domain 2263 + Api 794 (14 skipped). WS0's requests to WS1-WS4 are forwarded in their dispatch specs.
- Finding W1 (WS3, Codex, first pass 986b518): only Move ordering, optional note in hand-over/memory and ListKeysAsync; no
  RemoveAttachment service/controller, no cleanup, no activity mapping, no named test, no ADR 0142, format/test NOT RUN; the worker
  reported `failed`. Same Codex pattern as 3.5b/3.6/3.8. Its DECISION "agent-run repository optional in TaskCommands" rejected (a
  null repository silently skips the C4 refusal). Sent back (ctx_51dd9f23cda1) with an ordered 9-item checklist.
- WS5a (Codex) done: 4488ef8, all 6 named stub tests present (lead-checked by name), `node --test` 30/30 green, ADR 0144. Uses
  edit kind string `replaceFile`: to be checked against WS2's schema value at WS2 integration. Waits for the integration order.
- DECISION M2 (WS1 integration, 312a5d6): WS1 (Claude Code, 03e89ff) merged without conflict; all named tests present
  (lead-checked by name; the three F6 regressions failed on base per the report), ADR 0139 (index row added). Accepted DECISIONs:
  `AgentRun.Cancel` / `AgentRunOutcome.Cancelled` take an optional reason stored in `FailureReason` (edited outside WS1's owned
  files; needed for C11, no new column); the chain cap only stops opening a round; a retry without rounds is a normal queue; an
  Open round left on a task that moved on stays Open (the UI hides answering outside Backlog, WS4). Lead: AgentRun `reason`
  description also covers an agent-ended Cancelled run; redocly lint valid, bundle and JSON fixture regenerated (1-line diff).
  Build 0 warnings, format clean, Domain 2286 + Api 798 (14 skipped). WS1's requests to WS2/WS4/WS5 forwarded at their integration
  or in the WS5b brief.
- WS4 (Claude Code) done: dd03604; lint/typecheck/build green, colour grep 0; Figma MCP read 2:257 (2:445 NOT RUN: only a field
  removed); ADR 0143; WS1's four requests included. logic.spec.ts: 129 passed, 7 failing because they assert the old transition
  table (legitimately altered by C2; WS5b updates them). Pure helpers for WS5b: `sectionDefaults`, `isCountSection`,
  `sectionStorageKey` (lib/sections.ts), `allowedTargets`, `canDrop(card, to)` (lib/board/transitions.ts), `retryDisabledReason(run,
  task, user, context)`, `isRetryableRun`, `analystRetryDisabledReason`. Waits for the integration order (last).
- DECISION M3 (WS2 integration): WS2 (Claude Code, 998fd3e) merged without conflict; all 35 named tests present (lead-checked by
  name), ADRs 0140-0141 (index rows added). WS1's optional Cancelled reason preserved (executor line 400 passes `outcome.Reason`).
  Schema enum value is exactly `replaceFile` (matches WS5a). Template `implementer.v2` (numbered file sections). Budgets unchanged
  (C16, evidence in lead-repro-f8.md). Lead: `ReplaceFile` added to the contract `EditKind` (with the size rule), example template
  `implementer.v2`, ai-layer.md template list; redocly valid, bundle + fixture regenerated. Build 0 warnings, format clean, Domain
  2334 + Api 804 (14 skipped). The web `EditKind` type gains `ReplaceFile` at WS4 integration (WS4 already finished).
- DECISION M4 (WS3 integration): WS3 second pass (Codex; 82fcd86 on top of 986b518) has all 31 named tests (lead-checked by name),
  ADR 0142 (index row added), the agent-run repository required in TaskCommands, the file deleted only after the commit (the
  service returns the storage key after SaveChecked; the controller deletes and logs a failure), the cleanup hosted service
  registered in Program.cs. One conflict: `AuthorizationParityTests.PendingProjectAccess`, where WS2 and WS3 each removed their own
  now-implemented operation; both lines dropped (only ApproveAgentRunProposal and the two checkpoint operations stay pending).
  Build 0 warnings, format clean (line endings of the resolved file normalised), Domain 2353 + Api 817 (14 skipped).
- DECISION M5 (WS5a + WS4 integration): both merged without conflict; stub 30/30. Lead: web `EditKind` gains `ReplaceFile` (WS2
  request), the proposal/diff badge maps tone neutral and label "Replace file" (typecheck failed on the exhaustive tone maps
  otherwise). Web lint/typecheck/build green. ADR index rows 0143-0144.
- DECISION M6 (phase 4): ADR index rows 0135-0144 present; 0016 Superseded by 0135; 0040, 0069 and 0127 rows and headers name
  the parts amended by 0135/0137. coverage.md: 66 of 69 implemented (lead-checked: three actions still return NotImplementedYet:
  ApproveAgentRunProposal, ListTaskCheckpoints, AddTaskCheckpoint) and a post-3.8 row (new and changed operations). Parity:
  runtime-vs-contract and authorization parity green in Api.Tests at 69. Docs greps (Done terminal, context note required,
  ContextNoteRequired, "later iteration"): remaining hits are run-terminal statuses, the unrelated Commercial provider option, the
  historical brief quote in domain-model A-6 (annotated with ADR 0137) and the removal test; ADR 0127's 400 step amended. The
  Human / AI Agent segmented control of the reassign dialog is dialog 05 itself, which F5 keeps (the plain picker is humans only).
- WS5b (ctx_3c80c7dc0f79) hit the Claude 5-hour session limit at 12:34 (resets 15:50 Europe/Madrid) with work UNCOMMITTED in its
  worktree (spec edits in web/e2e/*.spec.ts plus regenerated screenshots of earlier batches, which must NOT be committed: only
  post-38-fixes/screens belongs to WS5b). Lead also hit its usage limit here. Resume: `/orchestration 5` -> send WS5b a resume
  note (commit its spec work, revert the old-batch screenshots, finish specs, full suite, report), then the live smoke
  (`E2E_PIPELINE_LIVE=1`, Spoon-Knife S/M/L), phases 6 (cross-review) and 7 (verification, final summary). Stack still running
  from d3a3034 (e2e override + --profile ai).
- WS5b resumed after the session-limit stop (send delivered, unlike 3.8) and finished: f6f250b, 93f2f16; merged without conflict.
  Every named spec and the five 1440x900 screenshots in `screens/` (lead viewed task-detail-expanded and agent-run-retry: the
  escalated run shows Implementer "stopped", `Detail: Edit #1 (README): SearchNotFound` and Retry with the optional instruction:
  F8a visible). Suite in foreground groups: 180+6+81+44 = 311 passed, 27 skipped, the 3.5b project-settings focus flake once
  (passed on rerun); no product defect, no fixme. Old-batch screenshots reverted, not committed. Accepted DECISION: the F6
  late-run E2E sets the task status via `sqlcmd` because C4 (no Move while any run is active) now closes the API path to the race
  entirely: C4 is a second, independent guard for F6 on top of the commit-time check (C11).
- Live smoke (lead, `--profile ai`, `E2E_PIPELINE_LIVE=1`, Ollama `qwen2.5:3b` on CPU, one run each, stack from d3a3034; G6 data,
  not a gate): README greeting (Hello-World) Succeeded, P/I/R Pass, 3 958 tokens, 56.4 s, 7-line patch touching README only. F8
  samples on Spoon-Knife: **S** Succeeded (P/I/R Pass, 10 450 tokens, 73.2 s); **M** Succeeded (P/I/R Pass at the first implementer
  attempt, 5 653 tokens, 53.6 s); **L** Succeeded after 3 reviewer bounces (9 stages, 21 000 tokens, 136.8 s). Before the fix M and L
  escalated Blocked "invalid after 3 attempts" (lead-repro-f8.md). One run per sample: the model is nondeterministic (M passed once
  and failed once before the fix), so this is evidence, not a guarantee. F8 (d) did not trigger: no model-limitation entry needed.
- Review 1 (Claude Code, ctx_aeef6468f5f8, d064898): 2 high, 7 low; verdicts (b) F6 invariant pass, (d) F3 pass, (e) F2 pass,
  (a) pass with doc defects, (c) fail on line-number stripping, (f) pass except R1-04. Lead triage:
  - FIXED R1-01 (high) and R1-02 (high), R1-03 (low): copied `n| ` prefixes are stripped only when the file has no line of that
    shape, and the replacement only when every line of it is numbered; `replaceFile` the same (`SearchMatcher.HasNumberedLines`).
    Tests EditSetReplaceFileOfNumberedFileKeepsRealPrefixes, EditSetModifyNumberedSearchKeepsRealNumberedLinesInReplacement,
    EditSetModifyNumberedSearchInNumberedFileIsNotStripped (all three failed before the fix, lead-checked).
  - FIXED R1-04 (low): Retry requires `syncStatus === "Succeeded"` too; logic.spec cases Failed and Syncing.
  - FIXED R1-05..R1-09 (low): flows agent-run.md / reassignment.md describe RetryAgentRun; task-status.md row 12
    ReturnToDoingOnRetry; refinement-round.md sequence uses the new Create signature; rule-coverage E-04 cites current tests; ADR
    0127 header and body name the removed placeholder note.
  Build 0 warnings, format clean, Domain 2356 + Api 817 (14 skipped), web lint/typecheck green, logic.spec 143/143.
- Review 2 (Claude Code, ctx_38305ee8e951, last cycle): R1-01..R1-09 confirmed fixed with new counter-examples; (c) and (f) pass.
  4 new, all low. Lead triage:
  - FIXED R2-01: an exact match in an all-CRLF file converts the replacement to CRLF also for a one-line search (test
    EditSetModifyOneLineSearchMultiLineReplaceKeepsCrlf). Pre-existing (3.8).
  - ACCEPTED R2-02 (DECISION): a partly numbered replacement or `replaceFile`, or a numbered one for a file that holds real `n| `
    lines, is applied with the prefixes. Why: stripping there is exactly what corrupted real lines (R1-01/02), and the result is
    visible in the proposal diff the human approves, so nothing is silent. Rejected: refusing such edits with a hint (would also
    refuse legitimate edits of files written in that shape and costs a retry on the 3B model).
  - FIXED R2-03: a search of blank numbered lines only is not stripped (test EditSetModifyBlankNumberedSearchOnlyIsNotStripped).
    Both new tests failed before the fix (lead-checked).
  - FIXED R2-04: ADR 0040 header names ADR 0141 for retries; coverage.md bullet closed.
  Build 0 warnings, format clean, Domain 2358 + Api 817 (14 skipped). Phase 6 closed after 2 cycles.
- Phase 7 (lead):
  - Static: build 0 warnings, format clean, Domain 2358 + Api 817 (14 skipped); redocly lint valid, bundle and fixture regenerated
    with no diff, 69 operations; web lint/typecheck/build green; stub 30/30; logic.spec 143/143.
  - `down -v`, then e2e override on fresh volumes (at 8ab4b8b): 305 passed, 27 skipped, **1 failed**: agent-handover-ui "a
    successful run shows the proposal ..." (the diff not rendered in the "Change proposal" section). Passes 3/3 alone. Root cause
    (real, low): the Proposal section opens by default only on a task in Review; after the run turns Succeeded the page refetches
    the task once, and that refetch can land before the hand-back moves the task to Review, so the proposal stays collapsed until a
    reload. FIXED 7e0aab7: the default is also open for a Succeeded run whose task is still in Doing (DECISION, small extension of
    F1's "Proposal (task in Review)"; rejected: a delayed second refetch, timing-dependent); logic.spec cases added.
  - DEVIATION (lead mistake): that `down -v` was given `--profile ai`, so it also removed the Ollama volume the plan wanted to keep;
    both models were pulled again for the `--profile ai` run (no other effect).
  - `--profile ai` on fresh volumes (e2e override + Ollama, `E2E_AI=1`, `OLLAMA_MODEL=qwen2.5:3b`, at 7e0aab7): **324 passed, 9
    skipped, 0 failed** (19.2 min); the proposal test passed.
  - Live smoke 2 (same stack, `E2E_PIPELINE_LIVE=1`, 4/4 specs passed; outcomes are observations): README Succeeded (4 017 tokens,
    51.6 s); **S** Succeeded (10 430, 67.7 s); **M** Succeeded at the first implementer attempt (5 738, 43.3 s); **L** Escalated
    `ReviewLoopLimit` after 4 reviewer bounces, reason "The reviewer bounced more than 3 times." visible (33 194 tokens, 485 s), no
    invalid-output escalation. Across both smokes: no run ended "stopped" without a terminal state and reason; no SearchNotFound
    escalation (the F8 failure mode); L's remaining limit is reviewer strictness of the 3B model (G6 data, Retry offered).
  - Final `down -v` without `--profile ai`, then `--profile ai down` without `-v` to remove the Ollama containers and the network:
    only `taskpilot_taskpilot-ollama-data` remains (models kept). Reviewer worktrees removed with `orca worktree rm`; every
    workstream branch kept (never pushed).

## Final summary

Branch `feat/post-38-fixes` (from `main` @ cd4b7a1), not pushed. Agents: 6 Claude Code workers (WS0, WS1, WS2, WS4, WS5b, 2
reviewers), 2 Codex workers (WS3 with one send-back, WS5a) + the Codex probe.

| Item | Result |
|---|---|
| F1 collapsible sections | Done: shared `CollapsibleSection`, `aria-expanded`/`aria-controls`, unmounted content, latched defaults, localStorage `taskpilot.section.<userId>.<sectionId>` (C22); ADR 0143. Phase 7 fix: Proposal also opens on a Succeeded run still in Doing. |
| F2 attachments | Done: main column under Description; `TaskItem.RemoveAttachment`, `RemoveAttachment` (DELETE, 204, If-Match), file deleted after commit, idempotent orphan cleanup on Api start (rows kept, keys < 10 min kept, root-checked); activity `AttachmentRemoved` = 19; ADRs 0136, 0142. |
| F3 transitions | Done: ToDo/Backlog from any status (`ReturnToToDo`, `ReturnToBacklog` from Done, reopen clears `ResolvedAt`), allowed while blocked, refused with 409 `Tasks.AgentRunActive` while a run is active; client mirror, board drop zones, MoveMenu; ADR 0135 supersedes 0016. |
| F4 retries | Done: analyst `QueueAnalystRun {mode: retry}` (automatic chain cap `MaxRounds`, total cap `MaxManualRounds` = 10, `RefinementRound.Supersede`), pipeline `RetryAgentRun` (fresh run, optional instruction to memory, clears agent-set blocks only, `ReturnToDoingOnRetry`), activity `AgentRunRetried` = 20; ADRs 0138, 0139, 0141. |
| F5 picker | Done: humans only; hand-over only through dialog 05. |
| F6 defect | REPRODUCED (stub and Ollama) and FIXED. Root cause: `AnalystEffects` committed the round on fresh state without re-checking Backlog (only start was checked), so a promote/start during the model call left a round on a ToDo/Doing task. Guards: Backlog at start and at commit (else Cancelled "Task left Backlog.", nothing posted), no auto re-queue outside Backlog, answers to closed rounds queue nothing, pipeline never creates rounds; plus C4 (no move while a run is active) as an independent API-level guard. Unit + E2E regressions (the E2E sets status via sqlcmd because C4 closes the API path). ADR 0139. |
| F7 context note | Done: optional and stored when given; no "First assignment" placeholder; `ContextNoteRequired` removed; instruction stays mandatory; ADR 0137 (0040/0127 amended). |
| F8 defect | REPRODUCED (Ollama: M and L escalated Blocked "invalid after 3 attempts", shown as Implementer "stopped") and FIXED. Root causes: the edit contract was too hard for a 3B model with no corrective feedback (search text not in the file), the reason was generic, and there was no way forward. Fixes: tolerant matching (exact → decoded → whitespace window, never ambiguous; numbered file sections with safe prefix stripping), retry feedback with the top-3 closest lines, `ReplaceFile` for files ≤ 8 KiB, `failureDetail` + escalation kind in the API and panel, `ProviderTimeout`, implementer timeout 600 s, Retry. Live: S/M/L all Succeeded in smoke 1; smoke 2 S/M Succeeded, L ended at the reviewer loop limit with a visible reason. ADRs 0140, 0141, 0144 (stub). |
| F9 contract/docs | Done: 69 operations (66 implemented, 3 still 501 as before), redocly valid, bundle no diff; architecture, flows, state machines, rule coverage, error table, running-locally updated; ADR index 0135-0144. |
| F10 tests | Done (counts below). |

Test counts, before -> after: Domain 2216 -> 2358; Api 794 -> 817 (14 skipped both); stub 24 -> 30; logic.spec 143 (all
green); Playwright e2e override 263 passed / 23 skipped / 1 flaky -> 305 / 27 / 1 failed then fixed (7e0aab7); `--profile ai` 264 /
24 / 0 -> 324 / 9 / 0. Build 0 warnings and format clean throughout.

Deviations from the TFG report (to state in the CAT3 text):
- Requirement 8a "reassignment requires context": the context note is now optional (ADR 0137); the task itself and the mandatory
  agent instruction carry the context.
- ADR 0016 "Done is terminal": superseded by ADR 0135; Done can be reopened to ToDo or Backlog (ResolvedAt cleared).
- Analyst round limit: `MaxRounds` (3) now limits only the automatic re-evaluation chain; manual retries are capped at 10 rounds
  per task in total (ADR 0139).

For Pablo to review:
- R2-02 (accepted): edits with partly numbered text, or numbered text for files that contain real `n| ` lines, are applied with the
  prefixes; visible in the proposal diff.
- The F6 E2E needs the Docker CLI (it skips without it) and sets the status through sqlcmd.
- `RemoveAttachment` checks `If-Match` before the archived-project rule (ADR 0142), unlike other writes.
- `PromoteTask` (score confirmation) has no active-run check; C4 covers Move only (by contract).
- L sample still escalates sometimes at the reviewer loop limit with `qwen2.5:3b` (model quality, G6); Retry is the way forward.
- Flakes seen across the batch: project-settings keyboard focus (3.5b) and smoke "wrong password" timeout, both passed on rerun.
- Lead mistake: one `down -v` with `--profile ai` dropped the Ollama volume; models were re-pulled.
- Branches to merge: `feat/post-38-fixes` into `main` (not pushed).
