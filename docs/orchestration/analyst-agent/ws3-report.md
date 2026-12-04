# WS3 report - Agents API

## Summary

Implemented the eight agent run and refinement API operations, shared analyst queueing, guard coverage, API option binding, and the required unit and HTTP tests. The lead's `feat/analyst-agent` port was merged and dispatch failure logging now uses `IAgentRunLog.Warning` with the fixed event `AgentRunPublishFailed`; Codex version: GPT-6 (Codex), mode: Default.

## Files

- `src/TaskPilot.Domain.Impl/Agents/Runs/**` and `src/TaskPilot.Domain.Impl/Agents/Refinement/**`: queue, cancel, read, answer, confirm and availability services.
- `src/TaskPilot.Domain.Impl/Projects/Access/ProjectAccessCoverage.cs`: Guard coverage for the eight operations.
- `src/TaskPilot.Domain.Impl/DomainServiceCollectionExtensions.cs`: registered application services.
- `src/TaskPilot.Api/Controllers/Agents/AgentRunsController.cs`, `RefinementRoundsController.cs`, `Contracts/Agents/AgentMappings.cs`: API actions and response mapping.
- `src/TaskPilot.Api/AgentServiceCollectionExtensions.cs`, `Program.cs`: bind and validate `AnalystOptions` from `Agents:Analyst`.
- `src/TaskPilot.Domain.Tests/Agents/Runs/**`, `src/TaskPilot.Domain.Tests/Agents/Refinement/**`: service tests.
- `src/TaskPilot.Api.Tests/Http/AgentApiHarness.cs`, `AgentApiHttpTests.cs`: HTTP tests.
- `src/TaskPilot.Domain.Tests/Common/Conventions/DependencyConventionTests.cs`: narrow 3.6 WS3 dependency allowance.
- `src/TaskPilot.Api.Tests/Auth/AuthorizationParityTests.cs`, `src/TaskPilot.Domain.Tests/Projects/Access/ProjectAccessCoverageTests.cs`: parity fixtures updated for the newly implemented operations.

## Decisions implemented (R/C ids)

- R9/C11/C14: run queue pre-checks follow the required order; availability reports the open third round for evaluation; dispatch occurs after commit and is bounded to ten seconds.
- R8/R9/C15: answers create a human comment and link it to the question in one unit of work; a final answer attempts re-evaluation in a second unit of work.
- R9/C5: all operations resolve their task through `ProjectAccessGuard`; writes check archived projects first; cancellation requests cancellation and terminal runs conflict.
- M2: used the merged `IAgentRunLog` logging port in Domain.Impl without adding a logging package; warning event and fields are fixed and exception text is omitted.

## Tests added (each one named)

Domain.Tests (32):

- QueueRejectsArchivedProject
- QueueRejectsMissingProviderWith409Code
- QueueRejectsMaxRoundsReached
- QueueAllowsEvaluationOfAnsweredThirdRound
- QueueRejectsOpenRoundWithUnansweredQuestions
- QueueRejectsTaskNotInBacklog
- QueueRejectsBlockedTask
- QueueRejectsActiveRun
- QueuePreCheckOrderIsArchivedProviderRoundsQuestionsStatusActive
- QueueCopiesBudgetFromProviderConfig
- QueueRaisesQueuedEventWithHumanActor
- QueuePublishesAfterCommit
- QueueMapsUniqueViolationToRunAlreadyActive
- QueueSucceedsWhenPublishFails
- QueueCreatesAnAnalystRun
- AnswerCreatesHumanCommentAndLinksIt
- AnswerOfLastQuestionQueuesReevaluation
- AnswerOfNotLastQuestionDoesNotQueue
- AnswerKeepsAnswerWhenReevaluationPreCheckFails
- AnswerRejectsClosedRound
- AnswerRejectsAlreadyAnsweredQuestion
- AnswerRejectsQuestionOfOtherRound
- AnswerRejectsEmptyBody
- ConfirmRejectsAfterPromotion
- ConfirmRejectsRoundNotReady
- ConfirmSetsScoreOnReadyRoundOfBacklogTask
- CancelQueuedRunCancelsAtOnce
- CancelRunningRunRequestsCancellation
- CancelTerminalRunIsRunNotActive
- ListRoundsReturnsAvailabilityWithReason
- ListRunsIsNewestFirstWithCursorAndStatusFilter
- GetRunOfInaccessibleTaskIsNotFound

Api.Tests (11):

- QueueAnalystRunReturns202WithLocationAndRetryAfter
- QueueAnalystRunReturns409Codes
- AnswerRefinementQuestionReturnsAnswerResult
- ConfirmRefinementScoreReturns409AfterPromotion
- CancelAgentRunReturns202
- CancelAgentRunReturns409ForTerminalRun
- GetAgentRunRetryAfterOnlyWhileActive
- ListTaskAgentRunsPaginates
- EveryAgentOperationIsNotFoundWithoutAccess
- WritesOnArchivedProjectReturn409
- NoAgentOperationAnswers501

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (from `src/`) | PASS, 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` (from `src/`) | PASS |
| `dotnet test TaskPilot.slnx -c Release` (from `src/`) | PASS: Domain.Tests 1,839 passed; Api.Tests 756 passed, 14 skipped; authorization parity and runtime-vs-contract parity included |

## DECISION items

- The existing authorization parity fixtures still listed implemented WS3 actions as pending. Removed those eight entries and added their IDs to the existing coverage unit test so the enforced access contract is represented in both checks.
- Added `QueueCreatesAnAnalystRun` as the thirty-second service test to meet the brief's stated count in addition to each explicitly named test.

## Requests for changes outside owned files

- None.
