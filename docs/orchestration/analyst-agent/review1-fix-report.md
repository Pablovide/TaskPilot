# Review 1 fixes - task 3.6 report (agent: Claude Code)

Branch `Pablovide/feat-analyst-agent-review1-fix` from `feat/analyst-agent` @ 24e8567. All 15 findings of `review1.md` are
handled: 13 fixed in code and docs, R1-08 documented as accepted, R1-14 deferred with a DECISION. No migration, no package, no
`docs/api/**` change.

## Per finding

| Id | Result | How | Tests |
|---|---|---|---|
| R1-01 (high) | Fixed | New seam in `Runtime/Abstractions`: `AgentRunOutcome.Succeeded(ChangeProposal? proposal = null, IAgentRunEffects? effects = null)`, `IAgentRunEffects.ApplyAsync(AgentRunApplyContext(Run, Task, Now))`. Handlers stage nothing. `AgentRunExecutor.SucceedAsync`: `DiscardChanges()`, re-read the run tracked (terminal or other attempt -> stop; pending cancellation -> Cancelled), re-read the task tracked, apply the effects, `Succeed(proposal)`, `SaveCheckedAsync`. On `PreconditionFailed` it repeats up to `SuccessCommitRetries` = 3 more times with the output in memory, then Fails "The run failed unexpectedly." (Warning `SuccessCommitConflict`). The model is never called again. `AnalystRunHandler` returns `Succeeded(effects: AnalystEffects(output))`; `AnalystEffects.ApplyAsync` re-reads the project, the open round (tracked) and the round count. ADR 0115/0116/0119 amended. | `AgentRunSuccessCommitTests`: `EffectsAreAppliedOnFreshTrackedState`, `ConflictAtTheSuccessCommitReappliesWithoutCallingTheModelAgain`, `ConflictsBeyondTheRetriesFailTheRunWithTheGenericReason`, `ACancellationRequestBeforeTheSuccessCommitWins`, `WorkStagedOutsideTheEffectsIsNotCommittedOnSuccess`; `AnalystRunHandlerTests.NothingIsStagedBeforeTheCallReturns` (rewritten); E2E (1) |
| R1-02 (high) | Fixed | Follows from R1-01: on the fresh task, blocked or out of Backlog, the round is still stored (Ready, or the next round with its questions) and `PromoteToToDo` fails into the R8 branch; the run Succeeds. | `AnalystEffectsTests.PromotionFailureKeepsRoundReadyAndSucceeds` (block during the call), `TaskMovedDuringTheCallStillStoresTheRoundAndSucceeds`, `BlockedDuringTheCallWithQuestionsStillOpensTheRound`; E2E (2) |
| R1-03 (med) | Fixed | `AgentRunReasons.ProjectArchived` = "The project is archived.". Checked in the handler before any model call and again in `AnalystEffects.ApplyAsync` (returns Failed, the executor writes only the transition). Row added to the analyst.md failure table. | `AnalystRunHandlerTests.ArchivedProjectAtStartFailsWithoutCallingTheModel`, `AnalystEffectsTests.ArchivedDuringTheCallFailsAndWritesNothing`, `AgentRunSuccessCommitTests.EffectsThatRefuseFailTheRunAndWriteNothing`, `AgentRunReasonsTests` (15 reasons); E2E (3) |
| R1-04 (med) | Fixed | `StructuredCallHooks.CommitRun` takes a `RunUsageCommit(template, usage, model, at)`. `AgentRunSession.CommitUsageAsync` applies it (`RecordPromptTemplate`, `AddUsage`, which escalates an overrun the same way) to a fresh read in a scope of its own, through the session gate, retrying a conflict in a new scope (max 3). The session never saves the tracked run any more, so no row version is carried between scopes (the old `_version` bookkeeping and the "refresh once without events" rule are gone; Start and the terminal transitions always re-read). | `AgentRunSuccessCommitTests.UsageCommitNeverCommitsWorkStagedBeforeACall` (stage, call, Failed: nothing persisted, usage and template kept); existing `UsageCommitConflictIsRefreshedOnceAndRetried`, `UsageKeptOnCancel`, `OverrunInsideTheExecutorEndsEscalatedWithUsageKept` |
| R1-05 (med) | Fixed | `outcome.Proposal` goes to `fresh.Succeed(...)`. 3.8's handler returns `Succeeded(proposal, effects)` whose effects replay `RecordStage` on the fresh run (zero usage). | `AgentRunSuccessCommitTests.PipelineSuccessCarriesItsProposal` (registered fake Pipeline handler), `PipelineSuccessWithoutProposalFailsWithTheGenericReason` |
| R1-06 (med) | Fixed | `UpdateAsync` of `TaskItemRepository`, `RefinementRoundRepository`, `AgentRunRepository` throws `InvalidOperationException("Detached aggregate: load it tracked before updating it.")` (`Repositories/DetachedAggregate`). No production caller passed a detached aggregate (the tests showed none); the analyst handler no longer touches the untracked rounds at all. Fakes: the runtime fakes now model EF tracking (per-scope copies of each run with a row version, copy-back on save, `PreconditionFailed` on a stale version, refusal of instances the scope did not hand out); `FakeTaskItemRepository`, `FakeRefinementRoundRepository` and the API services' `FakeAgentRunRepository` refuse updates of instances they did not hand out through a tracked read or `AddAsync`. The analyst harness now re-reads the task like the executor (the guard caught it). | `DetachedAggregateUpdateTests` (Api.Tests: 3 refusals + tracked accepted), `AgentRunSuccessCommitTests.UpdatingARunTheScopeDidNotLoadIsRefused`, `ASaveOfAStaleCopyConflicts`; the whole task/agents suite runs on the guarded fakes |
| R1-07 (low) | Fixed | `AgentRuntimeOptions.ValidateAgainst(AgentRunSweepOptions)`: `Heartbeat x 2 > HeartbeatTimeout` is a problem; `AddAgentWorker` adds it to the start-up refusal. `.env.example` comments. | `AgentRuntimeOptionsTests.DefaultsFitTwoHeartbeatsInTheSweepTimeout`, `AHeartbeatTooCloseToTheSweepTimeoutIsReported` (3 cases), `ExactlyTwoHeartbeatsPerTimeoutIsAccepted` |
| R1-08 (low) | Accepted | One sentence in messaging.md (and ADR 0116 amendment). No code change. | - |
| R1-09 (low) | Documented | `activity.md` (AgentRunFinished `durationMs` and the G6 query) and `state-machines/agent-run.md`: `StartedAt` / duration cover the last attempt; `FinishedAt - QueuedAt` as upper bound. No column. | - |
| R1-10 (low) | Fixed | `KeepPromptTemplate` re-applies the execution's template id on the fresh run in `FinishAsync` and in the success path. | `AgentRunSuccessCommitTests.TemplateIsKeptWhenTheBudgetEscalatesBeforeAnyCall` |
| R1-11 (low) | Fixed | `IAgentRunLog.LlmCall(runId, runAttempt, callNumber, ...)`; `LoggerAgentRunLog` line `LLM call run {id} call {n} run attempt {a} ...`. (`call` as parameter name trips CA1716, hence `callNumber`.) | `AgentRunSuccessCommitTests.CallLineCarriesTheRunAttempt` (recovered run: call 1, run attempt 2) |
| R1-12 (low) | Fixed | `AgentRunConsumer` takes `IHostEnvironment`; `LogAttemptFailedDetail` only when `IsDevelopment()`. | None (the Worker has no test project; build only) |
| R1-13 (low) | Fixed | `CommentsSection`: agent question comments of a round have no Reply; while answerable (round Open, question unanswered, task Backlog) they show "Answer in refinement", which scrolls to and focuses `answerBoxId(questionId)` (new stable id in `lib/api/analyst.ts`, used by `RefinementSection`'s answer boxes and its focus-next logic). Other comments keep Reply. | lint/typecheck/build; no new E2E (the brief asks for none) |
| R1-14 (low) | Deferred | DECISION in ADR 0121 amendment: the "n questions" chip needs a board field; out of 3.6 scope. | - |
| R1-15 (low) | Fixed | `RefinementRoundEvaluated` gains optional `PromotionError`; `RefinementRound.RecordPromotionFailure(code)` amends the pending event through the new `AggregateRoot.ReplacePendingEvent`; `RefinementEvaluatedActivityHandler` writes `promotion`/`error` from it; `AnalystEffects` no longer writes a second entry (and no longer needs `IActivityEntryRepository`). UI: `describeActivity` renders "…: ready with score 5, but it could not be moved to ToDo (the task is blocked)". | `RefinementPromotionFailureTests` (3), `AnalystEffectsTests.PromotionFailureKeepsRoundReadyAndSucceeds` (no direct entry; handler data from the amended event); E2E (2) asserts one entry |

## DECISIONs taken here (recorded in code and ADRs)

- **Retry count.** "Repeat up to 3 times" = 1 application + 3 re-applications (`SuccessCommitRetries = 3`), then Failed with the
  generic reason and a Warning. ADR 0116 amendment.
- **Apply context carries `Now`, not a clock.** The effects never read a clock (the convention test allows clock reads in the
  analyst handler only); the executor passes `now()`.
- **Handler-staged work is dropped.** The success path starts from `DiscardChanges()`, so anything a handler stages outside its
  effects is never written (test `WorkStagedOutsideTheEffectsIsNotCommittedOnSuccess`). This makes "stage only in effects" a hard
  rule rather than a convention.
- **Usage commit retries.** A conflicting side-scope usage commit is retried on a fresh read in a new scope (max 3), always safe
  because each scope starts with no pending events.
- **Pipeline stages (3.8).** Replayed by the effects on the fresh run with zero usage, so the helper's usage is not counted twice
  (answers the review's note on `RecordStage(..., usage)`).
- **Runtime fakes model EF tracking.** Tests hold the stored run ("row"); code under test sees per-scope copies; a test that
  changes the stored run acts like another process (and `RuntimeStore.Touch` bumps its version). One existing assertion changed
  accordingly (`ResolvesHandlerByKind`: same id instead of same instance).
- **E2E (3) uses its own throwaway project** (archiving the spec's shared project would break the later tests).

## Verification

| Check | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (src/) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 2006 passed / 0 failed; Api.Tests 760 passed / 0 failed / 14 skipped (opt-in `LiveSql`, as before) |
| `npm run lint` (web/) | exit 0 |
| `npm run typecheck` (= `npx tsc --noEmit`, includes the e2e specs) | exit 0 |
| `npm run build` | exit 0 |
| Raw colour / arbitrary value grep in touched web files | 0 hits |
| New E2E in `api-analyst.spec.ts` ("human writes during a slow call (review 1)"): comment / block / archive 3 s into `[stub:slow]` | compile only; NOT RUN (the shared stack runs from the lead's checkout; the lead rebuilds and runs them) |

`npm ci` was run in `web/` to get the locked dependencies into this worktree (no package added, lockfile unchanged).

## Requests

- **Lead:** rebuild the stack from the merged branch and run `api-analyst.spec.ts` (the three new tests use `[stub:slow]`, about
  20 s each; expected tokens 110 in / 50 out per call, as in the existing specs). Also re-run `analyst-ui.spec.ts` and
  `task-detail-edit.spec.ts` (Reply is unchanged on ordinary comments).
- `docs/api/**`: no request. It lists no C4 reason texts (grep for the existing reasons finds none), so the new reason
  "The project is archived." needs no API doc change.
