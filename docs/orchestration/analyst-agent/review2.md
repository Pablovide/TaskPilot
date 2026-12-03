# Review 2 - task 3.6, review 1 fixes (agent: Claude Code)

Scope: `d014cda..5ac1c7e` of `feat/analyst-agent` (fix commit 76aee3e, report ea7693b), read against `review1.md`,
`review1-fix-brief.md` and `review1-fix-report.md`. Read-only on product code; live probes against the shared e2e stack (lead's
checkout at 389f1d5 = 5ac1c7e + docs, `docker-compose.e2e.yml`, llm-stub, fast sweep). Probe scripts were kept outside the repo.

**Summary: 0 high, 1 medium, 0 low, 3 nit.** All 15 review 1 findings are handled as the brief decided (13 fixed, R1-08
accepted, R1-14 deferred). Every probe that can run live holds on the stack: R1-01, R1-02, R1-03, R1-11, R1-13, plus a cancel,
a move, several writes and a Worker restart during the call. The new success seam is bounded, re-applies on fresh state, never
calls the model twice, and cancellation still wins. The one medium finding is about 3.8: the seam's documented plan for pipeline
stages (replaying `RecordStage` in the success effects) loses the mid-run stage persistence that the interrupt/resume design
depends on, and it loses stage-driven escalations.

## Findings

### R2-01 (medium) - Pipeline stages cannot be persisted mid-run or on a non-success outcome; the 3.8 plan in the docs contradicts the resume design

Evidence:
- After R1-04, nothing a handler does reaches the database before the terminal commit, except the run row's usage and template
  (`AgentRunSession.CommitUsageAsync` applies only `RecordPromptTemplate` + `AddUsage` from a `RunUsageCommit`). The success path
  starts from `DiscardChanges()` and `FinishAsync` (Failed / Escalated / Cancelled) does too
  (`AgentRunExecutor.cs:306`, `:381`). Effects run only on success (`AgentRunExecutor.cs:321`).
- ADR 0115 amendment and `ai-layer.md` (Extension points) say 3.8's `PipelineRunHandler` "keeps its stage results in memory" and
  its success effects "replay `RecordStage` on the fresh run with zero usage". Three consequences:
  1. **Interrupt and resume is lost.** `state-machines/agent-run.md` (Interrupt and resume) shows `RecordStage(Planner) ...
     RecordStage(Architect)` committed during attempt 1, a crash, then attempt 2 resuming at `NextStage = Implementer` ("Stages
     kept"). With stages only in memory until success, a crash restarts the pipeline from the first stage and re-pays every
     stage's tokens.
  2. **Stage-driven escalations are lost.** `RecordStage` is what escalates a run (`agent-run.md` table: `StageOutcome.Blocked`
     -> Blocked, review/test loop caps, `StageLimit`). If the handler returns `Escalated`, `FinishAsync` discards the stage that
     caused it (the Blocked stage's output is never stored). If instead the replay in the effects escalates the fresh run,
     `fresh.Succeed` fails and the executor maps it to Failed "The run failed unexpectedly." (`AgentRunExecutor.cs:334-338`),
     which hides the real escalation.
  3. **Per-stage usage is lost.** Replaying with zero usage stores every `StageExecution` with zero tokens, so the per-stage
     accounting (C3/G6) is gone.
- `AgentRunApplyContext` says the effects "only read" `Run` ("the executor applies `Succeed`"), while ADR 0115 / ai-layer.md
  tell 3.8 to call `RecordStage` on it. The two texts contradict each other.

Nothing breaks in 3.6 (the Analyst has no stages). But the seam was meant to stay generic for 3.8 (brief, R1-01), and the
documented plan does not work.

Fix (concrete; keeps R1-04's guarantee that the shared unit of work is never saved mid-run):
- Add a run-row progress commit next to the usage commit, owned by the executor and exposed to handlers through
  `AgentRunContext`. For example, `Task<Result> RecordStageAsync(PipelineStage, string output, StageOutcome, ReviewFindingKinds,
  TokenUsage usage, CancellationToken)`, implemented by `AgentRunSession` like `CommitUsageAsync`: a fresh read in its own scope,
  `RecordStage` on it (stage, usage and any escalation in one row write), retried on conflict, `AgentRunLostException` when the
  row is no longer this execution's. The stage's call must then not add its usage twice. Either the helper's per-attempt commit
  stays usage-only and `RecordStage` is called with zero usage (the stage keeps its own tokens in a separate field), or the
  helper takes an optional "commit as stage" variant. Pick one in 3.8's ADR.
- The executor already copes with a row that escalated in a side scope (`FinishAsync` / `SucceedAsync` return `Finished` on a
  terminal fresh row), so a stage-driven escalation then ends correctly.
- For 3.6, fix the docs now so 3.8 does not build on the wrong plan: ADR 0115 amendment bullet "3.8", `ai-layer.md` Extension
  points, and the `AgentRunApplyContext` remark. They should say that stages are committed per stage through an executor side
  scope (to be added by 3.8) and are not replayed by the success effects. The success effects carry only the proposal.

### R2-02 (nit) - Promotion-failure wording when a human already moved the task to ToDo

Evidence (probe P4): a human moved the task Backlog -> ToDo (score 3) during the call. The run Succeeded, the round was stored
Ready with confirmed score 5, and the one `RefinementEvaluated` entry carries `error: "Tasks.InvalidTransition"`. The UI renders
it as "...: ready with score 5, but it could not be moved to ToDo (the task is no longer in Backlog)"
(`web/src/lib/activity.ts:207,213`), while the task is in ToDo. The behaviour is exactly what the brief decided. Only the
sentence reads oddly, and the task's score (3) now differs from the round's confirmed score (5) with nothing explaining it.

Fix: for `Tasks.InvalidTransition`, render "..., not applied: the task had already left Backlog". Optionally add a line to
analyst.md's failure table saying the human's move and score win and the round's confirmed score is informational.

### R2-03 (nit) - activity.md type table row 7 still says RefinementEvaluated is "not written in this task"

Evidence: `docs/domain/activity.md:54` reads `| 7 | RefinementEvaluated | reserved for 3.6/3.7 | not written in this task | not
written in this task |`. The decisions paragraph below it (amended by R1-15) and the code (`RefinementEvaluatedActivityHandler`)
write it with `{v, roundNumber, outcome, proposedScore, confirmedScore?, questions, promotion?, error?}`. This predates the fix
diff, but the R1-15 amendment touched this section and left the row behind.

Fix: fill row 7 like rows 8/9: source `RefinementRoundEvaluated` (3.6), the fields above, and the example
`{"v":1,"roundNumber":1,"outcome":"Ready","proposedScore":5,"confirmedScore":5,"questions":0,"promotion":"Failed","error":"Tasks.Blocked"}`.

### R2-04 (nit) - Question comments briefly show Reply while the rounds query loads

Evidence: `CommentsSection.tsx` builds `questionComments` from `rounds.data?.items ?? []`. Until `useRefinementRounds` resolves,
an agent question comment is not known as a question, so it renders the ordinary Reply button for a moment and then swaps it for
"Answer in refinement". A fast click in that window opens a plain reply, which is what R1-13 set out to prevent. The live probe
(after the page settled) showed the correct state.

Fix: while `rounds.isPending`, render no Reply on agent-authored comments (or on all comments). Only human comments need Reply
at once.

## Per-finding verdict (review 1)

| Id | Brief decision | Verdict | Test(s) | Live |
|---|---|---|---|---|
| R1-01 (high) | Apply effects on fresh tracked state after the last call; retry up to 3 on `PreconditionFailed`; never a second model call | **Fixed** | `AgentRunSuccessCommitTests` (fresh state, conflict re-apply without model call, retries exhausted -> generic reason, cancel wins, staged-outside dropped); `AnalystRunHandlerTests.NothingIsStagedBeforeTheCallReturns`; E2E (1) | P1: comment 3 s into `[stub:slow]` -> Succeeded, attempt 1, tokens 110/50/160, task ToDo score 5, one `AgentRunStarted`, stub `slow` count +1. P6: 3 comments + PATCH during the call -> same, attempt 1, +1 call |
| R1-02 (high) | Blocked / out of Backlog -> round stored, R8 promotion failure, run Succeeds | **Fixed** | `AnalystEffectsTests.PromotionFailureKeepsRoundReadyAndSucceeds`, `TaskMovedDuringTheCallStillStoresTheRoundAndSucceeds`, `BlockedDuringTheCallWithQuestionsStillOpensTheRound`; E2E (2) | P2: block during call -> Succeeded attempt 1, 160 tokens, round 1 Ready (confirmed 5), task Backlog + blocked, exactly one `RefinementEvaluated` with `promotion:"Failed", error:"Tasks.Blocked"`. P4 (move to ToDo during call) -> Succeeded, round Ready, one entry `Tasks.InvalidTransition` (see R2-02) |
| R1-03 (med) | New reason "The project is archived." at start and at apply | **Fixed** | `AnalystRunHandlerTests.ArchivedProjectAtStartFailsWithoutCallingTheModel`, `AnalystEffectsTests.ArchivedDuringTheCallFailsAndWritesNothing`, `AgentRunSuccessCommitTests.EffectsThatRefuseFailTheRunAndWriteNothing`, `AgentRunReasonsTests`; E2E (3) | P3: archive during call -> Failed "The project is archived.", attempt 1, usage kept (160), 0 agent comments, 0 rounds, task Backlog. P3b: queue on the archived project -> 409 `Projects.Archived` (start check covered by unit test only) |
| R1-04 (med) | Usage commit in a side scope, coherent versions; unit test stage-then-fail persists nothing | **Fixed** | `AgentRunSuccessCommitTests.UsageCommitNeverCommitsWorkStagedBeforeACall` + existing usage tests | Implicit: every probe run kept its usage, heartbeats every 5 s during the 20 s call caused no conflict, no Warning in Worker/Api logs. See R2-01 for what this does to 3.8 |
| R1-05 (med) | `Succeeded(proposal)` passed to `Succeed`; fake Pipeline test | **Fixed** | `PipelineSuccessCarriesItsProposal`, `PipelineSuccessWithoutProposalFailsWithTheGenericReason` | n/a (no Pipeline handler) |
| R1-06 (med) | Detached `UpdateAsync` throws; fakes refuse foreign instances | **Fixed** | `DetachedAggregateUpdateTests` (Api.Tests, 3 refusals + tracked accepted); guarded fakes; `UpdatingARunTheScopeDidNotLoadIsRefused`, `ASaveOfAStaleCopyConflicts` | Every caller of the three `UpdateAsync` methods was checked: all pass tracked instances (`GetByIdAsync`, `GetLatestOpenByTaskAsync`, `ProjectAccessGuard.GetTaskAsync`, `AddAsync`). The untracked reads (`GetByTaskAsync` x2, `GetByProjectAsync`) feed only queries. Live: answer (200), re-evaluation, confirm score (409 `AlreadyPromoted` as expected), comment, block, move, PATCH, cancel (202) gave no 500 and no "Detached aggregate" in the Api log |
| R1-07 (low) | Refuse `Heartbeat x 2 > HeartbeatTimeout`; `.env.example` | **Fixed** | `AgentRuntimeOptionsTests` (defaults, 3 bad cases, exact boundary) | e2e config 5 s / 20 s starts (Worker healthy) |
| R1-08 (low) | Accept; one sentence in messaging.md | **Accepted as recorded** | - | - |
| R1-09 (low) | Document last-attempt duration | **Documented** (activity.md, agent-run.md) | - | - |
| R1-10 (low) | Re-apply template on the fresh run in `FinishAsync` | **Fixed** (`KeepPromptTemplate`, also in the success path) | `TemplateIsKeptWhenTheBudgetEscalatesBeforeAnyCall` | P5: run cancelled mid-call with zero usage still has `promptTemplate: "analyst.v1"` |
| R1-11 (low) | Run attempt as its own field on the LLM call line | **Fixed** | `CallLineCarriesTheRunAttempt` | Worker log: `LLM call run e74f8765-... call 1 run attempt 1 model stub-model tokens in 110 out 50 latency 20005 ms outcome Success`; after the restart probe: `LLM call run 9f9afb4f-... call 1 run attempt 2 ...` |
| R1-12 (low) | Detail log only in Development | **Fixed** (`IHostEnvironment` check) | none (Worker has no test project; accepted in the report) | not probed (needs a failing execution) |
| R1-13 (low) | No Reply on question comments; "Answer in refinement" focuses the box | **Fixed** (see nit R2-04) | lint/typecheck/build only | UI probe: `[stub:ask1]` task with one human comment -> 1 "Answer in refinement" (question comment, no Reply), 2 Reply (human comment, analyst preface). The click focused `TEXTAREA#refinement-answer-<questionId>` |
| R1-14 (low) | Defer, DECISION in ADR 0121 | **Deferred as recorded** | - | - |
| R1-15 (low) | One entry carrying the promotion failure | **Fixed** | `RefinementPromotionFailureTests` (3), `AnalystEffectsTests.PromotionFailureKeepsRoundReadyAndSucceeds` | P2/P4: one `RefinementEvaluated` entry with `promotion`/`error` |

## Regression checks (brief point 2)

- **Re-apply loop bounded:** `for (retry = 0; ; retry++)` exits on success, on a non-PreconditionFailed error (throws), on a
  non-success apply or Succeed refusal, on a terminal/foreign row, on a pending cancellation, and at `retry ==
  SuccessCommitRetries` (3). That gives at most 4 applications. OK.
- **Idempotent on retry / no duplicated comments or rounds:** each iteration starts with `DiscardChanges()` (=
  `ChangeTracker.Clear()`), so the previous iteration's comments, rounds, activity entries (added by in-process handlers during
  dispatch) and pending events go with the cleared instances. `AnalystEffects` keeps only the immutable output and re-reads
  project, open round and count. A unique-index collision on the round number maps to `PreconditionFailed` and is re-applied with
  the new count. In-process domain-event handlers are DB-only (activity writers, provider-config cache), so a failed save leaves
  no outside side effect. Live: P6 timeline shows each agent entry once. OK.
- **Cancellation discards everything:** the success path checks `IsCancellationRequested` on the fresh row first. A request
  saved between that read and the commit bumps the run row version, so the commit conflicts, and the next iteration sees the
  request and cancels. Live P5: Cancelled, 0 comments, 0 rounds, task Backlog. OK.
- **Crash between the side-scope usage commit and the terminal commit:** the row stays Running with the usage of every finished
  call. The heartbeat stops, so the sweeper interrupts it (attempt + 1) and the next execution calls the model again: tokens add
  up truthfully and nothing else was written. That window is milliseconds and was not hit live. A restart during the call (one
  allowed restart) recovered as expected: Succeeded, attempt 2, tokens 160 (the first call never returned), timeline
  `AgentRunStarted` x2, one `AgentRunFinished`. OK.
- **Version bookkeeping:** the session no longer saves the executor's tracked run. Heartbeat and usage write fresh reads in their
  own scopes through one gate. Start is saved before any side write, and every later executor save re-reads after
  `DiscardChanges()`. No path saves the stale tracked run after Start (`AdmitAsync` runs before Start, `FailDeadLetteredAsync`
  discards). OK.
- **Detached-update guards:** no API path updates a detached aggregate (see R1-06 row). OK.
- **Genericity for 3.8:** several calls per run work (each call's usage is committed on its own, and the budget is computed from
  the in-memory run that the helper also updates). Staged stages do not work: see **R2-01**.

## Docs vs code (brief point 3)

| Doc | Verdict |
|---|---|
| ADR 0115 amendment | Matches the seam, except the 3.8 bullet (R2-01) |
| ADR 0116 amendment | Matches (`SuccessCommitRetries` = 3 extra applications, `SuccessCommitConflict` Warning, side-scope writes, template re-apply, start-up refusal, R1-12, R1-08) |
| ADR 0118 amendment | Matches (`RunUsageCommit`, `LlmCall(runId, runAttempt, callNumber, ...)`, log text verified live) |
| ADR 0119 amendment | Matches (handler stages nothing; archived; blocked/moved; `ReplacePendingEvent`) |
| ADR 0121 amendment | Matches R1-13 (conditions = `CommentsSection` code) / R1-14 / R1-15 (text = `activity.ts`) |
| analyst.md (Effects, failure table) | Matches; new rows (archived, human writes during the call, 4 conflicts) agree with the code and the probes |
| activity.md | Duration caveat and RefinementEvaluated fields OK; type-table row 7 stale (R2-03) |
| messaging.md | R1-08 sentence present and accurate |
| agent-run.md | Duration note OK; the "Interrupt and resume" diagram (stages kept across attempts) is no longer achievable under the documented 3.8 plan (R2-01) |
| ai-layer.md | Executor / helper / log rows match; Extension points 3.8 paragraph wrong (R2-01) |

## Probe log

Stack: `taskpilot-*` containers healthy. Provider already set to the stub (`Ollama`, `http://llm-stub:11434`, `stub-model`).
Throwaway project `7dc159b1-cc71-4a26-88a1-b7f964cbef5d` (left active) plus one throwaway project archived by P3.

| # | Probe | Result |
|---|---|---|
| U | `dotnet test TaskPilot.Domain.Tests -c Release --filter` AgentRunSuccessCommitTests, AnalystEffectsTests, AnalystRunHandlerTests, RefinementPromotionFailureTests, AgentRuntimeOptionsTests, AgentRunExecutorTests | 84 passed, 0 failed |
| P1 | `[stub:slow]`, comment 3 s into the call (run `e74f8765-1ba5-4f7d-b3db-a8c559994393`) | comment 201; Succeeded, attempt 1, 110/50/160, `analyst.v1`; task ToDo score 5; 1 AgentRunStarted; stub slow calls +1 |
| P2 | `[stub:slow]`, block 3 s in (`5712d17f-b581-4abd-8bd1-662a321aa566`) | block 200; Succeeded, attempt 1, 160; task Backlog, blocked; round 1 Ready, confirmed 5; 1 RefinementEvaluated `{"promotion":"Failed","error":"Tasks.Blocked"}`; stub +1 |
| P3 | `[stub:slow]` in own project, archive 3 s in (`3375e30f-5001-4f32-9474-719bb0a12c17`) | archive 200; Failed "The project is archived.", attempt 1, usage 160 kept; 0 agent comments, 0 rounds, task Backlog. Queue afterwards: 409 `Projects.Archived` |
| P4 | `[stub:slow]`, move to ToDo (score 3) 3 s in (`48c5220e-f1d8-479d-9208-393f6baed8d2`) | move 200; Succeeded, attempt 1; task ToDo score 3; round Ready confirmed 5; 1 entry `error:"Tasks.InvalidTransition"` (R2-02) |
| P5 | `[stub:slow]`, cancel 3 s in (`cdd2b072-5998-42da-9a15-96affd652f0c`) | cancel 202; Cancelled, attempt 1, tokens 0 (aborted call reported none), template kept; 0 comments, 0 rounds, task Backlog |
| P6 | `[stub:slow]`, 3 comments + description PATCH 3 s in (`f940ecf1-b2d8-4ea1-a008-9afc528f088a`) | 201 x3, 200; Succeeded, attempt 1, 160; task ToDo score 5 with the new description; timeline `TaskCreated, AgentRunQueued, AgentRunStarted, CommentAdded x3, DetailsEdited, StatusChanged, RefinementEvaluated, CommentAdded, AgentRunFinished`; stub +1 |
| P7 | `[stub:ask1]` answer -> re-evaluation; `[stub:ready]` confirm score after promotion | run Succeeded; answer 200 (re-evaluation queued and run, 120 tokens in on round 2); ready run Succeeded; confirm -> 409 `Refinement.AlreadyPromoted` (expected) |
| UI | R1-13 Playwright (lead's `node_modules`), 1440x900 | 1 "Answer in refinement", 2 Reply (human comment, analyst preface), none on the question; click focused `TEXTAREA#refinement-answer-ff83643e-...` |
| R | Worker restart 4 s into a `[stub:slow]` call (`9f9afb4f-3ee7-4504-a14b-dc6fd38140d3`), the one allowed restart | Succeeded, attempt 2, 160 tokens; timeline AgentRunStarted x2, one AgentRunFinished; log `call 1 run attempt 2` |
| L | Worker and Api logs since probe start: `warn`/`fail`/`crit`, "Detached aggregate" | none |

NOT RUN: R1-12 live (it needs an execution that throws, and the shared stack's Worker runs with `ASPNETCORE_ENVIRONMENT=Development`,
where the detail line is allowed by design, so the Production branch cannot be observed here; code read only). Crash exactly between the usage commit and the success commit (a millisecond window that cannot be reached without code
changes; reasoned above). Full `dotnet test` / web lint/build (the lead and the fixer ran them; no product file changed here).
