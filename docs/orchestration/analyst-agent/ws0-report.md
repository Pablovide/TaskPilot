# WS0 report - Foundation (task 3.6, Claude Code)

## Summary

Built the shared foundation for the analyst agent: AgentRun lifecycle additions (queued event, heartbeat, model, prompt template,
cancellation request, truthful overrun accounting, sanitized reasons), RefinementRound rationale and re-evaluation, options
records, the stale-run query with its two indexes, the C8 runtime abstractions (interfaces and records only), the `AgentRunQueued`
activity type, the agents/tasks contract (C5, C11-C16) with bundle and fixture, the Api DTOs for runtime-vs-contract parity, ADRs
0113-0115, domain-model / schema notes and the analyst.md skeleton. No executor, handler, application service, migration or
screen. Every .NET test is green; the migration and `db/init/010-schema.sql` are the lead's.

## Files

- Domain.Contracts: `Agents/Runs/AgentRun.cs`, `AgentRunQueued.cs` (new), `AgentRunReasons.cs` (new), `AgentRunStaleness.cs`
  (new), `AgentRuntimeOptions.cs` (new), `AnalystOptions.cs` (new), `IAgentRunRepository.cs`; `Agents/Refinement/RefinementRound.cs`,
  `RefinementRoundEvaluated.cs`; `Agents/AgentErrors.cs`, `Agents/RefinementErrors.cs`; `Common/Messaging/AgentRunSweepOptions.cs`;
  `Tasks/Activity/ActivityType.cs`.
- Domain.Impl (new folder `Agents/Runtime/Abstractions/`): `IAgentRunHandler`, `AgentRunOutcome`, `AgentRunOutcomeKind`,
  `AgentRunContext`, `IPromptBuilder`, `PromptPlan`, `RenderedPrompt`, `PromptSection`, `PromptSectionNames`, `PromptTemplateId`,
  `IPromptTemplateStore`, `IStructuredCallHelper`, `StructuredCallResult` (factories), `StructuredCallResultOfT`.
- Infrastructure.Impl: `Persistence/Configurations/Agents/AgentRunConfiguration.cs`, `RefinementRoundConfiguration.cs`,
  `Persistence/Repositories/Agents/AgentRunRepository.cs`; `Seeding/DemoDataSeeder.cs` (broken caller, minimal fix).
- Api: `Contracts/Agents/AgentRunResponse.cs`, `RefinementRoundDto.cs`, `RefinementRoundList.cs`, `AnalystAvailability.cs` (new),
  `RefinementAnswerResult.cs` (new); `Controllers/Agents/RefinementRoundsController.cs` (only the response type of
  AnswerRefinementQuestion, action still 501). `Contracts/Tasks/ActivityEntryDto.cs` needed no change (it uses the domain enum).
- Tests: Domain.Tests (new files below, plus caller fixes in `RunTestData`, `RefinementTestData`, `TaskTestData`,
  `TaskCommandsTests`, `RefinementRound*Tests`, `AgentRun*Tests`, `ActivityTypeTests`, `DependencyConventionTests`), Api.Tests
  `Infrastructure/AgentRunMappingTests.cs` (new), `Fixtures/openapi.bundled.json`.
- Docs: `docs/api/modules/agents.yaml`, `modules/tasks.yaml`, `conventions.md`, `coverage.md` (Domain changes requested only),
  `dist/openapi.bundled.yaml`; `docs/adr/0113-agent-run-lifecycle-additions.md`, `0114-refinement-round-rationale-and-answers.md`,
  `0115-agent-runtime-abstractions.md`; `docs/domain/domain-model.md`; `docs/db/schema.md`; `docs/architecture/agents/analyst.md`.

## Decisions implemented (R/C ids)

- R2 / C6: `AgentRun.Queue(..., Actor queuedBy, now)` raises `AgentRunQueued(RunId, TaskItemId, Kind, Actor, TokenBudget,
  OccurredAt)`; `ActivityType.AgentRunQueued = 15`.
- R5 / C6: `LastHeartbeatAt`, `Heartbeat(now)`; `GetStaleAsync(queuedBefore, heartbeatBefore, max, ct)`; EF index
  `(Status, QueuedAt)`; filtered unique index `UX_AgentRuns_TaskItemId_Active` on `TaskItemId` `WHERE [Status] IN (0, 1)`.
- C3: `AddUsage` / `RecordStage` add overrunning usage, escalate with `TokenBudget`, still return `Agents.TokenBudgetExceeded`.
- C4: `AgentRunReasons` (14 texts); `Interrupt` uses "Worker interrupted too many times.".
- C5: `RequestCancellation(UserId, now)`, `CancellationRequestedAt/By`, `Agents.RunNotActive`; contract CancelAgentRun.
- C6: `Model` (200), `AddUsage(usage, model, now)` + old overload, `PromptTemplate` (100), `RecordPromptTemplate`, computed `Duration`.
- C7: round `Rationale`, `ProducedByRunId`, `EvaluationRationale`, `EvaluatedByRunId`, new `Evaluate`, event fields,
  `Refinement.RationaleRequired`, `Refinement.AlreadyPromoted`.
- C8: runtime abstractions (ADR 0115). C9: options with defaults and `Validate()`.
- C10-C12, C14-C16 and R9/R10: agents.yaml (QueueAnalystRun pre-check order with each 409, CancelAgentRun, `RefinementAnswerResult`,
  `RefinementRoundList.analyst`, new fields, ConfirmRefinementScore errors), tasks.yaml ActivityType + data shapes, conventions rows
  (`Agents.RunAlreadyActive`, `Agents.RunNotActive`, `Agents.ProviderNotConfigured` 409 copy, `Refinement.QuestionsUnanswered`,
  `Refinement.MaxRoundsReached`, `Refinement.AlreadyPromoted`, `Refinement.RationaleRequired`). C12: `AgentErrors.ProviderNotConfiguredConflict`.
- C13: no EfUnitOfWork change; the index name is exposed as `AgentRunConfiguration.ActiveRunPerTaskIndex`.

## Tests added

- `Domain.Tests/Agents/Runs/AgentRunQueueTests.cs`: QueueRaisesAgentRunQueuedWithTheRunTaskKindActorAndBudget, QueueAcceptsTheAgentAsActor, QueueWithoutActorIsAProgrammingError, ANewRunIsActiveHasNoHeartbeatModelTemplateOrCancellationRequest, TerminalRunsAreNotActive
- `Domain.Tests/Agents/Runs/AgentRunHeartbeatTests.cs`: StartSetsTheHeartbeat, HeartbeatMovesLastHeartbeatAtWhileRunning, HeartbeatOnAQueuedRunFailsWithNotRunning, HeartbeatOnATerminalRunFailsAndKeepsTheLastValue, InterruptBackToQueuedClearsTheHeartbeat, DurationIsFinishedMinusStarted
- `Domain.Tests/Agents/Runs/AgentRunCancellationRequestTests.cs`: RequestOnAQueuedRunCancelsItAtOnceByTheHuman, RequestOnARunningRunRecordsItAndKeepsTheRunRunning, ASecondRequestIsAnIdempotentSuccessThatKeepsTheFirst, RequestOnATerminalRunFailsWithRunNotActive, RequestWithoutAUserFails, TheExecutorFinishesARequestedCancellationAsTheHuman, UsageIsStillAddedWhileARequestIsPending, InterruptCancelsInsteadOfRequeuingARunWithAPendingRequest
- `Domain.Tests/Agents/Runs/AgentRunModelAndTemplateTests.cs`: AddUsageWithAModelRecordsIt, TheLastModelWins, ABlankModelKeepsThePreviousOne, TheOldOverloadAddsUsageWithoutAModel, AnOverrunStillRecordsTheModel, AModelOverTheMaximumLengthIsAProgrammingError, AddUsageWithAModelOnAQueuedRunFailsAndRecordsNothing, RecordPromptTemplateStoresTheTrimmedIdWhileRunning, RecordPromptTemplateOnAQueuedRunFailsWithNotRunning, RecordPromptTemplateRejectsBlankOrTooLongIds
- `Domain.Tests/Agents/Runs/AgentRunReasonsTests.cs`: EveryReasonHasTheContractText, ReasonsAreDistinctAndFitTheFailureReasonColumn
- `Domain.Tests/Agents/Runs/AgentRunStalenessTests.cs`: AQueuedRunOlderThanTheThresholdIsStale, AQueuedRunAtOrAfterTheThresholdIsNotStale, ARunningRunWithAnOldHeartbeatIsStale, ARunningRunWithAFreshHeartbeatIsNotStaleEvenIfItStartedLongAgo, AFreshlyStartedRunCountsFromItsStart, TerminalRunsAreNeverStale
- `Domain.Tests/Agents/Runs/AgentRuntimeOptionsTests.cs`: DefaultsAreTheContractValuesAndValid, NonPositiveIntervalsAreReported, AHeartbeatNotShorterThanTheTimeoutIsReported, NegativeOrMissingRetryDelaysAreReported
- `Domain.Tests/Agents/Runs/AnalystOptionsTests.cs`: DefaultsAreTheContractValuesAndValid, TemperatureIsBetweenZeroAndTwo, TokensAndQuestionsMustBePositive, MaxRoundsIsBetweenOneAndTen, RepositoryContextShareIsStrictlyBetweenZeroAndOne
- `Domain.Tests/Common/Messaging/AgentRunSweepOptionsTests.cs`: DefaultsAreTheContractValuesAndValid, EveryNonPositiveIntervalIsReported
- `Domain.Tests/Agents/AgentRunErrorsTests.cs`: RunAlreadyActiveIsA409, RunNotActiveIsA409, ProviderNotConfiguredConflictIsThe409CopyWithTheSameCodeAndText, RationaleRequiredIsA400, AlreadyPromotedIsA409
- `Domain.Tests/Agents/Refinement/RefinementRoundRationaleTests.cs`: CreateStoresTheTrimmedRationaleAndTheProducingRun, CreateWithoutARunIsAllowedForSeededRounds, CreateFailsWithoutARationale, CreateAcceptsUpTo2000CharactersAfterTrimming, EvaluateReadySetsTheNewProposalAsConfirmedAndRecordsRationaleAndRun, EvaluateNeedsAnotherRoundUpdatesTheProposalAndKeepsConfirmedNull, EvaluateFailsWithoutARationaleAndLeavesTheRoundOpen, EvaluateFailsWithARationaleOver2000Characters, EvaluateFailsWithoutAProposedScore, TheEvaluatedEventCarriesRoundNumberScoresAndQuestionCount, TheEventOfANeedsAnotherRoundHasNoConfirmedScore, AHumanCanStillOverrideTheConfirmedScoreOfAReEvaluatedRound
- `Domain.Tests/Agents/Runtime/RuntimeAbstractionsTests.cs`: SucceededAndCancelledOutcomesCarryNoReason, FailedAndEscalatedOutcomesCarryTheirReason, OutcomesWithoutReasonOrWithAnUnknownKindAreProgrammingErrors, ASuccessfulCallResultHasAValueAndNoOutcome, ATerminalCallResultHasAnOutcomeAndNoValue, ATerminalCallResultCannotBeASuccessOutcome, PromptTemplateIdRendersNameDotVersion, PromptTemplateIdRejectsInvalidNames, PromptTemplateIdRejectsVersionZero, TheMemorySectionNameIsReservedForTask37
- `Api.Tests/Infrastructure/AgentRunMappingTests.cs`: TheRunTableHasTheNewColumnsWithTheirMaxLengths, ASingleActiveRunPerTaskIsGuardedByAFilteredUniqueIndex, TheStaleQueryHasAStatusAndQueuedAtIndex, TheRoundTableHasTheRationaleColumnsAndRunReferences, GetStaleAsyncTranslatesToTheStatusPredicateWithCoalesceOldestFirst, GetStaleAsyncRejectsANonPositiveMax

Changed to the new behaviour: `AgentRunTokenTests.AddUsageOverrunAddsTheUsageAndEscalatesWithTokenBudget`,
`AddUsageEscalatesWhenSingleUsageExceedsBudgetAndKeepsIt`, `RecordStageOverrunAddsTheUsageEscalatesAndRecordsNoStage`;
`AgentRunRecoveryTests.InterruptFailsTheRunOnceAttemptsAreUsedUp` (new reason); `AgentRunStatusEventTests.QueuingRaisesOnlyTheQueuedEventAndNoStatusChange`;
`ActivityTypeTests.ThereAreExactlySixteenMembers` and the `AgentRunQueued = 15` row.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (src/) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1807/1807; Api.Tests 745 passed, 14 skipped (live tests, env vars unset), 0 failed |
| Authorization parity (`AuthorizationParityTests`, 66 operations) | green |
| `npx @redocly/cli@latest lint docs/api/openapi.yaml` | valid, 0 errors, 0 warnings |
| bundle yaml + `--ext json` copied to the fixture | regenerated; re-running after the last edit gives no diff |
| Runtime-vs-contract parity (API started in Development with a dummy connection string, `/openapi/v1.json` diffed by script) | 66/66 operations, same method/path, same status codes (runtime adds only the pending 501); property sets equal for AgentRun, RefinementRound, RefinementRoundList, AnalystAvailability, RefinementAnswerResult, ActivityEntry |
| Live `GetStaleAsync` against SQL Server | NOT RUN: `LiveSql` tests call `MigrateAsync` and the migration is the lead's; the predicate is tested as a pure function and the SQL translation with `ToQueryString` |
| `web/` lint, typecheck, build, raw-colour grep; Playwright | NOT RUN: WS0 touches no web file and `web/node_modules` is absent in this worktree |

## DECISION items

- `ProducedByRunId` / `EvaluatedByRunId` are nullable (`AgentRunId?`): the demo seed has no run. Rejected: a fake id (dangling FK).
- `Rationale` over 2000 chars also answers `Refinement.RationaleRequired` (one code for 1-2000). Rejected: a second code.
- `Evaluate` with a zero score answers `Refinement.ScoreRequired` (existing code).
- `ProviderNotConfiguredConflict` is a static property, not a field, so the catalogue keeps unique codes (ErrorCatalogTests).
- `RequestCancellation` on a Queued run also sets `CancellationRequestedAt/By` (trace of who cancelled).
- `Interrupt` cancels (by the requester) a Running run with a pending request instead of re-queuing it (C5 rule enforced in the domain).
- `Interrupt` keeps `QueuedAt` and clears `LastHeartbeatAt`; the sweeper's re-publish is idempotent through the attempt check.
- An overrunning stage is not recorded but its usage is added (C3 for `RecordStage`).
- Blank model is ignored (previous model kept); model > 200 and template > 100 / blank are programming errors (exceptions).
- `AgentRuntimeOptions.Validate` also refuses Heartbeat >= RunTimeout; `AnalystOptions.Temperature` valid range 0..2 inclusive.
- `Validate()` returns `IReadOnlyList<string>` (empty = valid), no M.E.Options dependency in the domain.
- `CancellationRequestedBy` has an FK to `identity.Users` (NO ACTION) and an index.
- Rounds: FKs `ProducedByRunId`/`EvaluatedByRunId` -> AgentRuns (NO ACTION) with indexes; `Rationale` NOT NULL (migration default `''`).
- Runtime abstractions: namespace `TaskPilot.Domain.Agents.Runtime.Abstractions` (namespace = folder convention); one public type
  per file (`StructuredCallResult` factories split from `StructuredCallResult<T>`, CA1000); `IPromptTemplateStore.GetTemplate`
  and `templateId` parameter names (CA1716). `IPromptBuilder.Render` is part of the interface (shared budget check). Handlers
  never save; effects are staged after the last model call and committed by the executor with the terminal transition.
- `DependencyConventionTests` allows `TaskPilot.Domain.Agents.Runtime.Abstractions` to use the Tasks module (the context carries
  the task).
- New contract fields of `AgentRun` / `RefinementRound` / new schemas are `required` and nullable (always serialized), like 3.5a.
- `AnalystQueueBlocker` enum lists the six pre-check codes; used by `analyst.reason` and `reevaluationNotQueuedReason`.
- ConfirmRefinementScore error order: Projects.Archived, Common.ScoreInvalid, Refinement.AlreadyPromoted, Refinement.NotReady.
- `roundNumber` maximum raised to 10 (MaxRounds is configurable 1..10).
- agents.yaml had no `501` on the eight operations (as 3.5a found for admin.yaml): nothing to remove; the runtime still declares
  501 until WS3 implements the actions.
- Commit trailers: AGENTS.md forbids agent attribution; no `Co-Authored-By` trailer was added.

## Requests for changes outside owned files

- **Lead (migration + `db/init/010-schema.sql`):** AgentRuns `LastHeartbeatAt datetimeoffset(3) NULL`, `Model nvarchar(200) NULL`,
  `PromptTemplate nvarchar(100) NULL`, `CancellationRequestedAt datetimeoffset(3) NULL`, `CancellationRequestedBy uniqueidentifier
  NULL` (FK Users NO ACTION + index), `UX_AgentRuns_TaskItemId_Active` UNIQUE (TaskItemId) WHERE [Status] IN (0, 1), IX (Status,
  QueuedAt). RefinementRounds `Rationale nvarchar(2000) NOT NULL DEFAULT ''` for existing rows, `EvaluationRationale nvarchar(2000)
  NULL`, `ProducedByRunId` / `EvaluatedByRunId` (FK AgentRuns NO ACTION + indexes). Existing data could violate the filtered unique
  index if a task already has two active runs (none can today: nothing queues runs). Then a live `GetStaleAsync` test can be added.
- **Lead (`docs/adr/README.md`):** index rows for 0113, 0114, 0115 (Accepted).
- **Lead (`coverage.md` implementation rows, DemoDataSeeder):** seeder change is the minimal C7 caller fix (fixed rationale, no run).
- **WS1:** implement the abstractions; add a `DependencyConventionTests` allowance for `TaskPilot.Domain.Agents.Runtime` if it
  crosses modules; bind `AgentRuntimeOptions` / `AgentRunSweepOptions` and call `Validate()`; activity handler for
  `AgentRunQueued` (data `{kind, tokenBudget}`).
- **WS2:** use `Create(..., rationale, runId, now)` / `Evaluate(verdict, score, rationale, runId, now)`; the event already carries
  round number, scores and question count; complete `docs/architecture/agents/analyst.md`.
- **WS3:** remove `[ProblemResponse(501)]` and implement the eight actions; map the unique-index `PreconditionFailed` to
  `Agents.RunAlreadyActive`; use `AgentErrors.ProviderNotConfiguredConflict`; fill the new DTO fields.
- **WS4:** add `AgentRunQueued` to `web/src/lib/api/types.ts` / `web/src/lib/activity.ts`, and the new AgentRun / round /
  `RefinementAnswerResult` / `AnalystAvailability` fields.
