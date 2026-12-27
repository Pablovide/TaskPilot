# WS0 - Foundation (agent: Claude Code)

Read `docs/orchestration/full-pipeline/shared-rules.md` and `contract.md` first; both are part of this brief. ADR: 0162. The other workstreams start from your result.

## You OWN

- `src/TaskPilot.Domain.Contracts/Agents/Runs/**` (`PipelineOptions`, `PipelineProfile`, `ChangeProposal`, `AgentRunReasons`; `AgentRun` only if a
  test shows a defect), `PipelineStageBudget.cs`, `PipelineOutputValidator.cs`, `PipelineServiceCollectionExtensions.cs`.
- `PipelineRunHandler.cs` only to pass the run's profile to the budget and to add the TestLoopLimit text (F1). WS1 writes the stages; until
  then an Architect or Tester stage ends as today (Failed, generic reason).
- Option binding of the Api and the Worker (their `Agent*ServiceCollectionExtensions.cs`), `.env.example`.
- `docs/api/**`, the DTOs and `AgentMappings` (C8), `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`.
- Docs: `docs/api/coverage.md`, `docs/dev/running-locally.md`, `docs/architecture/state-machines/agent-run.md`, `docs/domain/domain-model.md`,
  the domain rows of `docs/domain/rule-coverage.md`, ADR 0162 and the header notes of ADR 0123 and 0124.
- Tests: `PipelineProfileTests`, `PipelineOptionsTests`, `PipelineOutputValidatorTests`, budget tests, the golden test, the Api tests of the DTOs,
  the choreography test of F1.

## Work, in this order

1. **Goldens (F0, C9), alone in the FIRST commit, before any production change.** Drive the real handler and the real prompt builder with the
   existing `PipelineHarness` through: planner; implementer; reviewer bounce; implementer after it; reviewer. Store one golden file per call
   and compare in `MinimalPromptsAreUnchanged`. Give the test no "update" switch. Check that it fails when a template byte changes, then
   undo that change; say so in the report.
2. Options, removal of the refusal, budget by profile (C7), validator rules `Architect` and `Tester` (F2, F4 bounds, same style of fixed
   messages), `ChangeProposal.StaticValidationOnly` (C6).
3. F1: domain test gaps. Check what the choreography does on TestLoopLimit and that a retry is allowed; add what is missing.
4. F6 contract: `ChangeProposal.designNotes`, stage detail `architect` and `tester`, profile description, one Full example. 69 operations.
   Lint 0/0, re-bundle, regenerate the fixture (`docs/api/README.md`; the JSON fixture is the same bundle with `--ext json`), parity green.
5. Docs above. `running-locally.md`: how to enable Full, cost, `Agents__RunTimeoutSeconds` 1500 recommended on CPU and never above 1700, more
   tokens per run. `agent-run.md`: a Full diagram and table next to the Minimal ones.

## Tests (named; a report that misses one is sent back)

`MinimalPromptsAreUnchanged`, `FullProfilePassPathRunsTheFiveStages`, `FullProfileBounceRoutingFollowsTheFindings` (theory: Design, Pattern, Other,
None, Design+Other, Pattern+Other), `FullProfileTesterBounceGoesToTheImplementerThenReviewerAndTester`,
`FullProfileTesterBounceAfterAReviewerBounceKeepsBothCounters`, `FullProfileFourthReviewerBounceEscalatesReviewLoopLimit`,
`FullProfileFourthTesterBounceEscalatesTestLoopLimit`, `FullProfileTesterBlockedEscalatesBlocked`, `FullProfileStageCapEndsTheRunWithLoopsLeft`,
`TestLoopLimitFlagsTheTaskBlockedAndCanBeRetried`, `FullProfileIsAccepted`, `ArchitectAndTesterOutputTokensMustBePositive`,
`MinimalBudgetWeightsAreUnchanged`, `FullBudgetSharesTheRemainderOverTheStagesStillExpected` (theory over the five stages: 20/100, 15/80, 40/65,
15/25, 10/10), `StageOutsideTheProfileHasNoBudget`, `ArchitectOutputBounds`, `TesterOutputBounds`, `StageDetailOfArchitectAndTesterIsMapped`,
`ProposalCarriesTheDesignNotes`.

Also run `npx @redocly/cli@latest lint docs/api/openapi.yaml`. No Docker needed.
