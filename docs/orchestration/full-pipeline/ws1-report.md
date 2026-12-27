# WS1 report - Handler, prompts, resume

Branch `Pablovide/full-pipeline-ws1`. Status: done.

## Summary

A Full run goes through Planner, Architect, Implementer, Reviewer and Tester and ends with a proposal that has the design notes and the
static-validation line. Feedback and resume come from one function of the recorded stages (`PipelineProgress`), so a resumed run sends
the same prompts as an uninterrupted one. The Minimal golden files, templates and test are untouched and pass.

## Files

- Handler: `PipelineRunHandler`, `PipelinePromptInput`, new `PipelineProgress`; new templates `architect.v1`, `implementer.v3`,
  `reviewer.v2`, `tester.v1`. `PipelineStageBudget` and `PipelineOutputValidator` needed no change.
- Memory: `TaskSummaryComposer`.
- Tests: new `FullPipelineRunHandlerTests`; `PipelineHarness` and `PipelineRuns` (profile argument, scripts); `TaskSummaryComposerTests`.
- Docs: ADR 0163, headers of 0128 and 0129, `pipeline.md`, `ai-layer.md`, `rule-coverage.md` (A-20 to A-23, A-25, A-26). `activity.md`
  needed no change.

## Decisions implemented

F0, F1 (handler), F2, F3, F4, F5 (sequence, feedback, resume, proposal), F6 (run summary, documents), F8 (handler and prompt tests), C3, C4,
C5, C6 (proposal and run summary), C10, C11.

## Tests added

`FullPipelineRunHandlerTests`: `FullHappyPathRunsFiveStagesAndSucceedsWithProposal`,
`FullDesignBounceGivesTheArchitectFeedbackPreviousNotesAndDiff`,
`FullImplementerAfterADesignBounceReceivesTheNewNotesTheFeedbackAndThePreviousDiff`, `FullOtherBounceSkipsTheArchitect` (other, none),
`FullTesterBounceGoesToImplementerReviewerTester`, `FullReviewerAfterATesterBounceReceivesTheTestFeedback`,
`FullTestFeedbackIsGoneAfterThatReview`, `FullTesterBlockedEscalates`,
`FullFourthTesterBounceEscalatesTestLoopLimitWithTheDomainReason`, `FullInvalidArchitectOutputIsRetriedThenEscalated`,
`FullInvalidTesterOutputIsRetriedThenEscalated`, `FullTokenBudgetExhaustedAtTheTesterEscalates`,
`FullCancellationBetweenStagesEndsCancelled`, `FullResumeAfterEachRecordedStageMatchesAnUninterruptedRun` (13 cut points),
`FullResumeWithUnreadableStageFails` (11 points, two kinds of damage each), `MinimalRunFinishesAsMinimalUnderAFullConfiguration`,
`FullRunFinishesAsFullUnderAMinimalConfiguration`, `FullProposalCarriesDesignNotesAndTheStaticLineWhateverTheModelClaims`,
`MinimalProposalTextIsUnchanged`, `FullStagesRecordTheirTemplates`, `FullPromptsKeepUntrustedTextInsideSections`,
`InjectionInDesignNotesOrTestSummaryStaysData`, `NewTemplatesNameEverySectionTheyReceive`, `FullRequiredSectionsAreNeverCut` (extra, C10).

`TaskSummaryComposerTests`: `FullRunSummaryIncludesDesignNotesAndStaticValidation`, `MinimalRunSummaryIsUnchanged`.

No existing assertion changed. Four temporary mutations each made tests fail and were undone: test feedback kept after its review, tester
bounce ignored as feedback, profile always Minimal, static line removed.

## ADRs

0163 written (Accepted). 0128 and 0129 marked as amended by it.

## Verification

| Command (from `src/`) | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test` of `TaskPilot.Domain.Tests`, Release | 2541 passed, 0 failed, 0 skipped |
| `dotnet test` of `TaskPilot.Api.Tests`, Release | 934 passed, 0 failed, 32 skipped |

The two test projects are all the tests of the solution; they ran at the same time instead of through one `dotnet test TaskPilot.slnx`.

Not run: the 32 skipped opt-in tests (live PostgreSQL, Git network, providers), Docker, E2E and `web/` commands. The new templates were
not tried with a real model; the tests use scripted answers. The resume test rebuilds the row a crash leaves; a real Worker restart in a
Full run is WS5.

## DECISION items

1. One handler; only the recorded-stage state moved out. Rejected: a class per profile or per stage, most of each stage is shared.
2. The architect gets `files` uncut, like the implementer. Large files therefore cost tokens twice per cycle.
3. A resumed run fails only for an unreadable output that its next stage needs. An old output nobody reads again does not end the run.
4. An empty recorded design or test summary counts as unreadable.
5. The run summary adds `Design:`, `Validation:` and `Test loops:` lines in Full. Both texts are cut to 600 characters, the limit of the
   review rationale. The headline does not change.
6. The tester treats a missing test as a defect only when the task, the instruction or the plan asks for it. Otherwise most small
   changes would bounce.
7. ADR 0128 is marked as amended too, because it describes the run summary.

## Requests outside owned files

- Lead, `docs/adr/README.md`: add
  `| [0163](0163-architect-tester-routing-and-static-validation.md) | Architect and tester stages, feedback routing and the static-validation line | Accepted |`
  and mark 0128 and 0129 as "Accepted (amended by 0163)".
- Lead, `AgentRunActivityData.Finished` and `web/src/lib/activity.ts`: the `AgentRunFinished` entry has `reviewCycles` but no
  `testCycles`, so the timeline does not show test loops (F6 asks to check it). The files are not WS1's. `AgentStageCompleted` is generic
  over the stage and needs no change; no new test was added for it.
- WS3: a retried call keeps the same sections and appends messages, so counting bounces by `test-feedback` / `review-feedback` is safe.
  After a design bounce both the architect and the implementer prompts have `review-feedback`. The review after a passing review and a
  tester bounce has `test-feedback`; no reviewer prompt ever has `review-feedback`.
