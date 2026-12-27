# WS0 report - Foundation

Branch `Pablovide/full-pipeline-ws0`. Status: done.

## Summary

The Full profile is accepted by the options, has its own budget weights, output bounds and output limits, and is described in the API
contract. The rendered Minimal prompts are pinned by golden files committed alone, before any production change. The handler still has no
architect or tester stage: until WS1, a Full run ends Failed with the generic reason after its planner.

## For the next workstreams

- WS1: `PipelineStageBudget.Weight(stage, profile)`, `RemainingWeight(stage, profile)`, `CallBudget(tokenBudget, tokensUsed, stage, profile)`;
  `PipelineOutputValidator.Architect` / `.Tester`; `PipelineOptions.ArchitectMaxOutputTokens` / `.TesterMaxOutputTokens`;
  `ChangeProposal.StaticValidationOnly`. The handler already passes `run.Limits.Profile` to the budget.
- WS4: stage `detail` has the members `planner`, `architect { designNotes }`, `implementer`, `reviewer`, `tester { outcome, testSummary }`,
  exactly one of them set. The proposal has `designNotes` (`""` in Minimal). `detail.tester.testSummary` is the model's text without the
  static line; `proposal.testSummary` of a Full run carries the line.
- WS4: the web types do not have these members yet; WS0 did not touch `web/`.

## Files

- Contracts: `PipelineOptions`, `PipelineProfile`, `ChangeProposal`. `AgentRun` and `AgentRunReasons` needed no change.
- Impl: `PipelineStageBudget`, `PipelineOutputValidator`, `PipelineRunHandler` (budget argument, TestLoopLimit text).
- Api: `AgentRunStageDetailDto`, `ChangeProposalDto`, `AgentMappings`, one argument in `AgentRunsController.GetAgentRunProposal`, a comment in
  `AgentServiceCollectionExtensions`.
- Contract: `docs/api/modules/agents.yaml`, the YAML bundle, the JSON fixture, `coverage.md`.
- Docs: ADR 0162, headers of 0123 and 0124, `running-locally.md`, `agent-run.md`, `domain-model.md`, `rule-coverage.md` (A-20 to A-25),
  `.env.example`.
- Tests and golden files: below.

The Worker binds the options by reflection, so the two new keys needed no code there. `docker-compose.yml` already passes them (D3).

## Decisions implemented

F0, F1, F5 (options, budget, refusal, timeout documentation), F6 (contract and the documents WS0 owns), C6 (constant), C7, C8, C9.

F1: the domain rules were right; no defect found. `FlagTaskBlockedOnRunEscalated` handles every kind but MissingContext and
`RetryAgentRunService` accepts any escalated run, so TestLoopLimit already worked. Only the handler text and the test were missing.

## Tests added

- `MinimalPromptGoldenTests`: `MinimalPromptsAreUnchanged` (five golden files).
- `PipelineProfileTests`: `FullProfilePassPathRunsTheFiveStages`, `FullProfileBounceRoutingFollowsTheFindings`,
  `FullProfileTesterBounceGoesToTheImplementerThenReviewerAndTester`, `FullProfileTesterBounceAfterAReviewerBounceKeepsBothCounters`,
  `FullProfileFourthReviewerBounceEscalatesReviewLoopLimit`, `FullProfileFourthTesterBounceEscalatesTestLoopLimit`,
  `FullProfileTesterBlockedEscalatesBlocked`, `FullProfileStageCapEndsTheRunWithLoopsLeft`.
- `RetryAgentRunServiceTests`: `TestLoopLimitFlagsTheTaskBlockedAndCanBeRetried`.
- `PipelineOptionsTests`: `FullProfileIsAccepted`, `ArchitectAndTesterOutputTokensMustBePositive`.
- `PipelineStageBudgetTests`: `MinimalBudgetWeightsAreUnchanged`, `FullBudgetSharesTheRemainderOverTheStagesStillExpected`,
  `StageOutsideTheProfileHasNoBudget`.
- `PipelineOutputValidatorTests`: `ArchitectOutputBounds`, `TesterOutputBounds`.
- `AgentApiHttpTests`: `StageDetailOfArchitectAndTesterIsMapped`, `ProposalCarriesTheDesignNotes`.

Existing assertions changed (F5 only):

- `PipelineOptionsValidateRejectsFullProfileWithClearMessage` is replaced by `FullProfileIsAccepted`: the refusal is gone.
- `AddPipelineAgentRegistersTheHandlerOptionsAndTemplates` loses its last line, which expected the refusal of Full.
- `StageBudgetSplitsTheRemainderByTheC22Weights` moved into `MinimalBudgetWeightsAreUnchanged` with the same numbers plus the weights.

Golden test: it passed on the base code. One letter changed in `planner.v1.md`, `implementer.v2.md` and `reviewer.v1.md`, one file at a
time, made it fail each time; every change was undone and the templates have no diff.

## ADRs

0162 written (Accepted). 0123 and 0124 marked as amended by it.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test` of `TaskPilot.Domain.Tests`, Release | 2492 passed, 0 failed, 0 skipped |
| `dotnet test` of `TaskPilot.Api.Tests`, Release | 934 passed, 0 failed, 32 skipped |
| `npx @redocly/cli@latest lint docs/api/openapi.yaml` | valid, 0 errors, 0 warnings |
| Fresh bundles compared with the committed YAML and JSON | identical; 69 operations |

The two test projects are all the tests of the solution; they ran at the same time from the Release build instead of through one
`dotnet test TaskPilot.slnx`.

Not run: the 32 skipped tests, which are opt-in (live PostgreSQL, Git network and providers); Docker, the E2E suites and every `web/`
command, because WS0 touches none of them. No live Full run was possible: the stages are WS1.

## DECISION items

1. The golden test also pins the token sizes asked of the repository-context and memory providers. Budget weights change a prompt only
   through them, and short fixed texts would hide a change.
2. The profile is the last parameter of the budget methods, without a default, so a caller cannot forget it.
3. `FullProfileStageCapEndsTheRunWithLoopsLeft` uses the default cap: three design bounces and three tester bounces use exactly 20
   executions, so both counters are at 3 and neither loop is exceeded. With the default limits a run cannot reach the cap earlier.
4. `running-locally.md` recommends 1.5 times the Minimal token budget. It is arithmetic, not a measurement: the first-pass shares are
   20 / 15 / 40 / 15 / 10 against 30 / 50 / 20, and the planner has the largest loss (30 to 20).
5. `GetAgentRun` has two named examples (Minimal running, Full succeeded) instead of one.
6. The F1 choreography test lives in `RetryAgentRunServiceTests`, whose fixture has the block and the retry together.

## Requests outside owned files

- Lead, `docs/adr/README.md`: add the row
  `| [0162](0162-full-pipeline-profile-by-configuration.md) | The Full pipeline profile, chosen by configuration | Accepted |` and mark 0123
  and 0124 as "Accepted (amended by 0162)".
- WS1, `docs/architecture/agents/pipeline.md`: the profile table still says that `Validate()` rejects Full.
- WS4, `web/src/lib/api/types.ts` and `pipeline.ts`: add the new members; the comment "Architect and Tester are task 9b" is outdated.
