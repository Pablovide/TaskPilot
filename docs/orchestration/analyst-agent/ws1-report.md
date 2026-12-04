# WS1 report - Shared agent runtime (task 3.6, Claude Code)

## Summary

Built the generic agent runtime in Domain.Impl and the Worker. It has an executor with an attempt/heartbeat admission check,
Start committed before any model call, provider and handler checks, a linked run token (host stop + RunTimeout + cancellation
watcher), a heartbeat in its own scope, outcome mapping with effects discarded on non-success, and the dead-letter marking. It
also has a cancellation watcher, a delimited and escaped prompt builder with per-section budgets and a shrink order, an
embedded template store, and a structured call helper (invalid-output retries, provider backoff, per-attempt usage commit,
logging through the lead's `IAgentRunLog` port). The rest is the sweeper (domain sweep + Worker hosted service), the three
agent-run activity handlers (C16), a rewritten `AgentRunConsumer` and the `Agents:*` options binding. Every .NET check is green.
The only wiring left is one line in Worker `Program.cs`, which the lead owns: `AddAgentWorker` (see Requests).

## Files

- Domain.Impl `Agents/Runtime/` (new): `AgentRunExecutor`, `AgentRunExecutionResult`, `AgentRunAck`, `AgentRunAckAction`,
  `AgentRunSession` (internal), `AgentRunSnapshot` (internal), `AgentRunLostException` (internal), `AgentRunCancellationWatcher`
  (internal), `AgentRunSweep`, `AgentRunSweepResult`, `PromptBuilder`, `EmbeddedPromptTemplateStore`, `PromptTemplateAssembly`,
  `StructuredCallHelper`, `StructuredCallHooks`, `AgentCallOutcome`, `AgentRuntimeServiceCollectionExtensions`
  (`AddAgentRuntime`, `AddPromptTemplates`).
- Domain.Impl `Tasks/Activity/` (new): `AgentRunActivityData` (internal), `AgentRunQueuedActivityHandler`,
  `AgentRunStartedActivityHandler`, `AgentRunFinishedActivityHandler`.
- Worker: `AgentRunConsumer.cs` (rewritten), `AgentRunSweeper.cs` (new), `AgentWorkerServiceCollectionExtensions.cs` (new,
  `AddAgentWorker(services, configuration)`).
- Domain.Tests `Agents/Runtime/` (new): `RuntimeFakes.cs`, `RuntimeHarness.cs`, `AgentRunExecutorTests.cs`,
  `AgentRunCancellationTests.cs`, `StructuredCallHelperTests.cs`, `TokenBudgetTests.cs`, `PromptBuilderTests.cs`,
  `AgentRunSweepTests.cs`, `AgentRunAckTests.cs`; `Tasks/Activity/AgentRunActivityHandlerTests.cs` (new);
  `Tasks/Activity/ActivityHandlerScanTests.cs` and `Common/Conventions/DependencyConventionTests.cs` (modified).
- Docs: `docs/adr/0116-agent-run-executor-delivery-and-recovery.md`, `0117-prompt-builder-sections-and-budgets.md`,
  `0118-structured-call-helper.md` (all Accepted); `docs/domain/activity.md` (agent-run entries + G6 query); this report.
- Merged `feat/analyst-agent` (41a91c1 logging port, 8487442) as the lead asked (M2), with no rebase.

## Decisions implemented (R/C ids)

- R2 / C8: executor per run kind via `IAgentRunHandler.Kind`; admission per `AgentRunDeliveryDecision` plus the attempt check;
  `Start` committed first; Pipeline without handler -> Fail "Pipeline arrives with task 3.8.".
- C4: no provider -> "No AI provider is configured."; timeout -> "The run timed out."; DLQ -> "The run failed unexpectedly.";
  provider/invalid-output reasons from `AgentRunReasons`; "Worker interrupted too many times." from `Interrupt`.
- R5 / C5: heartbeat every `HeartbeatSeconds` in its own scope; watcher before every call and every 2 s during a call;
  Cancelled by the requesting human; staged effects discarded; committed usage kept. A late request beats a success.
- C9 / R5: sweeper at startup + every Interval, one scope and unit of work per run, publish after commit, idempotent.
- Host stop leaves the run Running (`HostStopping` -> no ack); unexpected exception -> 3 in-process retries -> DLQ + mark failed.
- R3 / C2: sections task, conversation, previous-rounds, repository-context, memory; untrusted content in `<section>` tags,
  `& < >` escaped; fixed data sentence in the system prompt; template id recorded on the run.
- R4 / C3: per-section budgets; shrink repository first, then conversation; never calls with allowance <= 0; Escalate
  TokenBudget when nothing fits; overrun usage added then escalated.
- R7: 2 invalid-output retries with the error appended (never the model text), validation messages count as invalid output.
- Provider backoff 2 s / 8 s (`Agents__ProviderRetryDelaysSeconds`); ModelNotAvailable / ContextTooLarge / others fail at once.
- R6: one `LlmCall` Information log per call (run, attempt, model, tokens, latency, outcome); prompt/output only via `Detail`.
- R6 / C16: `AgentRunQueued`, `AgentRunStarted`, `AgentRunFinished` entries with model, tokens, cost (Ollama 0) and duration.
- G6: per-run evaluation SQL in `docs/domain/activity.md`.

## Tests added

Executor (`AgentRunExecutorTests`): StaleAttemptIsAckedWithoutStart, TerminalRunIsAckedAsDuplicate, UnknownRunIsDeadLettered,
DuplicateDeliveryOfRunningRunWithFreshHeartbeatIsIgnored, RedeliveryOfRunningRunWithStaleHeartbeatInterruptsThenStarts,
StartIsCommittedBeforeFirstLlmCall, ResolvesHandlerByKind, PipelineRunFailsUntil38, NoProviderFailsRun,
SucceededOutcomeSucceedsRun, FailedOutcomeFailsRunWithReason, EscalatedOutcomeEscalatesRun, TimeoutFailsRun,
HostStopLeavesRunRunning, UnexpectedExceptionIsNackedAndDeadLetterMarksFailed, DeadLetterOfAQueuedRunStartsAndFailsIt,
HeartbeatIsWrittenWhileRunning, UsageCommitConflictIsRefreshedOnceAndRetried.

Cancellation (`AgentRunCancellationTests`): CancelRequestedBetweenCallsCancelsRun, CancelRequestedDuringCallCancelsWithinPoll,
CancelledRunIsFinishedByTheHumanWhoAsked, PendingEffectsDiscardedOnCancel, UsageKeptOnCancel,
QueuedRunCancelledBeforeDeliveryIsIgnored.

Helper (`StructuredCallHelperTests`): SuccessReturnsTheValueAfterOneAttempt, InvalidOutputRetriedTwiceWithErrorAppended,
ThirdInvalidOutputEscalatesBlocked, ValidationFailureCountsAsInvalidOutput, ValidationFailingThreeTimesEscalatesBlocked,
ProviderUnavailableRetriedWithBackoff2And8Seconds, ProviderUnavailableFailsAfterTwoRetries, RateLimitedFailsAfterTwoRetries,
ModelNotAvailableFailsAtOnce, ContextTooLargeFailsAtOnce, OtherProviderErrorsFailAtOnce (x2), UsageAddedForEveryAttempt,
CancellationPropagates, CancellationBeforeACallMakesNoCall, LogsNoPromptAtInformation, TemplateIdRecorded.

Budget (`TokenBudgetTests`): RepositoryShrunkFirst, ConversationShrunkSecond, EscalatesWhenNothingFits,
NeverCallsWithNonPositiveRemainder, OverrunAddsUsageAndEscalates, OverrunInsideTheExecutorEndsEscalatedWithUsageKept.

Builder (`PromptBuilderTests`): SectionsInOrder, UntrustedContentEscaped (a `</section>` and "ignore previous instructions"
stay inside the delimiter), TrustedSectionsAreNotWrappedAsData, ConversationTruncatedFromOldest, OtherSectionsKeepTheirBeginning,
BudgetRespected, MemorySectionReservedAndEmpty, MemorySectionIsFilledWhen37GivesIt, TemplateIdRecordedOnThePlan,
CreatePlanRejectsBadInput, EmbeddedStoreReadsTemplatesByIdFromRegisteredAssemblies, EmbeddedStoreRefusesATemplateEmbeddedTwice.

Sweeper (`AgentRunSweepTests`): RepublishesOldQueued, InterruptsStaleRunningAndRepublishesNextAttempt,
RunningRunWithFreshHeartbeatIsLeftAlone, FailsAtMaxAttempts, CancelsStaleRunningWithRequest, IsIdempotent,
AConflictingSaveSkipsTheRunWithoutPublishing, OneBrokenRunDoesNotStopTheOthers.

Ack / DI (`AgentRunAckTests`): EveryResultHasItsBrokerAction (x5), AnUnknownResultIsAProgrammingError,
AddAgentRuntimeRegistersTheRuntimeOnce.

Activity (`AgentRunActivityHandlerTests`): QueuedEntryWithHumanActor, StartedEntry,
StartedHandlerIgnoresOtherTransitionsAndFinishedIgnoresStarts, FinishedEntryWithModelTokensCostDuration, OllamaCostIsZero,
FinishedEntryOfAnEscalationCarriesKindAndSanitizedReason, CancelledWhileQueuedHasTheHumanActorAndZeroDuration,
WithoutAProviderTheCostIsUnknown. `ActivityHandlerScanTests`: AgentRunEventsHaveTheirActivityHandlers (replaces
NoHandlerExistsForAgentActivityTypes).

## Verification

Run from `src/`:

- `dotnet build TaskPilot.slnx -c Release`: exit 0, 0 warnings, 0 errors.
- `dotnet format TaskPilot.slnx --verify-no-changes`: exit 0, no changes.
- `dotnet test TaskPilot.slnx -c Release`: exit 0; Domain.Tests 1889 passed, 0 failed; Api.Tests 745 passed, 14 skipped (live tests), 0 failed.
- Web checks (`npm run lint`, `typecheck`, `test`, `build`) and Playwright: NOT RUN (no web file touched; `web/node_modules` absent).
- Live SQL Server / RabbitMQ / Ollama: NOT RUN (the runtime is exercised over in-memory fakes; the G6 SQL was not executed).

## DECISION items

1. Domain time is a `Func<DateTimeOffset> now` parameter, not `TimeProvider.GetUtcNow` (the convention test forbids clock reads
   in the domain); `TimeProvider` is used only for timers and delays. Rejected: relaxing the convention.
2. Attempt rules: a Queued run starts only when `Attempt == message.Attempt`; a Running run is recovered only when
   `run.Attempt == message.Attempt + 1` with a stale heartbeat, or when the consumer retries its own execution
   (`ownedAttempt == run.Attempt`). Rejected: recovering any Running run on redelivery (two live executions).
3. A notice with an `x-death` header was dead-lettered before: the run is marked failed and the notice rejected, never run again.
4. A dead-lettered Queued run is started and then failed (the domain allows Fail only from Running); with a pending cancellation
   request it is cancelled instead.
5. A missing non-Pipeline handler or a missing task fails the run with "The run failed unexpectedly.".
6. A success the run refuses (`Succeed` returns an error) fails the run with the generic reason.
7. A cancellation request read after the handler returned success wins over the success (R5).
8. Cancelled without a request (should not happen) uses the Agent actor.
9. Section budget 0 is allowed and renders an empty section.
10. Trusted sections render as `### name` blocks without escaping; untrusted ones as escaped `<section>` tags (ADR 0117).
11. Conversation is truncated from the start; every cut snaps to a line boundary.
12. A template id embedded twice is refused (`InvalidOperationException`) rather than picking one.
13. A run-save conflict is refreshed and retried once (only with no pending events); a second conflict is not retried and
    goes to the consumer's retry.
14. `durationMs` is 0 when the run never started (cancelled while Queued).
15. Cost is forced to 0 for Ollama in the handler; it is null when no provider is configured. The provider kind used is the one
    configured at finish time.
16. An interruption (`Running -> Queued`) writes no activity entry; the next start writes `AgentRunStarted` with the new attempt.
17. The logged `attempt` is the call attempt within a structured call (1-3), not the run attempt.
18. `AddAgentWorker` registers `AnalystOptions` with TryAdd so WS2 or the lead may register their own first.
19. The consumer uses its own channel, prefetch 1, and `MaxDeliveryAttempts = 3` in-process retries (5 s x attempt).
20. The sweeper handles at most 100 runs per sweep and records errors per run without stopping.

## Requests for changes outside owned files

- Lead: add `builder.Services.AddAgentWorker(builder.Configuration);` to `src/TaskPilot.Worker/Program.cs`. Until then the
  Worker starts, but a delivered `RunAgentRun` cannot resolve `AgentRunExecutor` (nothing queues runs yet: QueueAnalystRun is 501).
- Lead: add the `Agents__*` variables to `docker-compose.yml` / `.env.example`: `Agents__RunTimeoutSeconds`,
  `Agents__HeartbeatSeconds`, `Agents__CancellationPollSeconds`, `Agents__ProviderRetryDelaysSeconds` (e.g. `2,8`),
  `Agents__Sweep__IntervalSeconds`, `Agents__Sweep__QueuedOlderThanSeconds`, `Agents__Sweep__HeartbeatTimeoutSeconds`,
  `Agents__Analyst__*`.
- Lead: rows for ADRs 0116, 0117 and 0118 in `docs/adr/README.md`; messaging.md / ai-layer.md updates (R10).
- WS0 / WS2 / lead: the domain convention forbids `TimeProvider.GetUtcNow`, so a handler cannot read "now" from
  `AgentRunContext.Clock`. Suggest adding `Func<DateTimeOffset> Now` to `AgentRunContext`; until then a handler should use the
  timestamps it is given.
- WS2: call `services.AddPromptTemplates(typeof(AnalystHandler).Assembly)`, add the `EmbeddedResource` line for `Prompts/*.md`
  to the csproj (lead), register the `IAgentRunHandler`, and add `RefinementEvaluatedActivityHandler` to the `AgentRunHandlers`
  list in `ActivityHandlerScanTests`. Expect merge conflicts in `ActivityHandlerScanTests` and `DependencyConventionTests`.
- Task 3.8: a Pipeline success must pass its proposal to `Succeed`; the executor's success path is the place to extend.
