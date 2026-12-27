# WS1 - Handler, prompts, resume (agent: Claude Code)

Read `docs/orchestration/full-pipeline/shared-rules.md` and `contract.md` first; both are part of this brief. Then `ws0-report.md`, ADR 0162, `docs/architecture/agents/pipeline.md`,
ADRs 0115-0118, 0129-0131, 0140. ADR: 0163. WS0 is in your base; WS3 (stubs) and WS4 (web) work in parallel.

## You OWN

- `src/TaskPilot.Domain.Impl/Agents/Pipeline/**` except `PipelineStageBudget.cs` and `PipelineOutputValidator.cs` (a needed change there is a DECISION
  in your report). New templates `architect.v1.md`, `implementer.v3.md`, `reviewer.v2.md`, `tester.v1.md`.
- `src/TaskPilot.Domain.Impl/Agents/Memory/TaskSummaryComposer.cs`, `AgentStageCompleted` data only if a test shows a gap.
- Tests under `Domain.Tests/Agents/Pipeline/**` (never the golden files or their test), `TaskSummaryComposerTests`, choreography tests.
- Docs: `docs/architecture/agents/pipeline.md`, `ai-layer.md`, the handler rows of `rule-coverage.md`, `docs/domain/activity.md` only if a
  stage row is wrong, ADR 0163, header notes of ADR 0129 (and any other your change amends).

## Work

1. The Full sequence in one handler with the run's profile as data (F0: never the option). Split into collaborators only if it stays
   readable that way.
2. Architect (F2), implementer and reviewer of Full (F3), tester (F4), with the section names of C3, never-shrinking sections of C10.
3. Feedback (C4) and resume (F5, C5) as one function of the recorded stages, used by both the fresh and the resumed path if you can: that is
   what makes them agree.
4. Proposal: design notes, static line (C6). Run summary in Full: design notes and tester text, with the static line, within
   `TaskSummary.BodyMaxLength`; the Minimal summary text does not change.
5. `pipeline.md`: sequence, inputs, outputs, budgets, failure table, and one prompt example per new stage printed by the real builder.

Templates: same structure and safety wording as the existing ones. `tester.v1` must forbid any claim that something was run. Write them for
a small local model: short, concrete, one example.

## Tests (named; a report that misses one is sent back)

`FullHappyPathRunsFiveStagesAndSucceedsWithProposal`, `FullDesignBounceGivesTheArchitectFeedbackPreviousNotesAndDiff`,
`FullImplementerAfterADesignBounceReceivesTheNewNotesTheFeedbackAndThePreviousDiff`, `FullOtherBounceSkipsTheArchitect`,
`FullTesterBounceGoesToImplementerReviewerTester`, `FullReviewerAfterATesterBounceReceivesTheTestFeedback`,
`FullTestFeedbackIsGoneAfterThatReview`, `FullTesterBlockedEscalates`, `FullFourthTesterBounceEscalatesTestLoopLimitWithTheDomainReason`,
`FullInvalidArchitectOutputIsRetriedThenEscalated`, `FullInvalidTesterOutputIsRetriedThenEscalated`, `FullTokenBudgetExhaustedAtTheTesterEscalates`,
`FullCancellationBetweenStagesEndsCancelled`, `FullResumeAfterEachRecordedStageMatchesAnUninterruptedRun` (theory: every cut point of a run with one
design bounce, one other bounce and one tester bounce; compare every remaining prompt byte for byte with the uninterrupted run),
`FullResumeWithUnreadableStageFails`, `MinimalRunFinishesAsMinimalUnderAFullConfiguration`, `FullRunFinishesAsFullUnderAMinimalConfiguration`,
`FullProposalCarriesDesignNotesAndTheStaticLineWhateverTheModelClaims`, `MinimalProposalTextIsUnchanged`, `FullStagesRecordTheirTemplates`,
`FullPromptsKeepUntrustedTextInsideSections`, `InjectionInDesignNotesOrTestSummaryStaysData`, `NewTemplatesNameEverySectionTheyReceive`,
`FullRunSummaryIncludesDesignNotesAndStaticValidation`, `MinimalRunSummaryIsUnchanged`.
