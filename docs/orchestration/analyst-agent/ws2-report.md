# WS2 report - Analyst handler (task 3.6, Claude Code)

## Summary

Built the Analyst `IAgentRunHandler` against WS0's abstractions: start checks, the five prompt sections (task, conversation,
previous rounds, repository context, trusted limits), the `analyst.v1` template with two few-shots, one `CallAsync<AnalystOutput>`
validated by `AnalystOutputValidator`, and the R8 effects (evaluate / create rounds with rationale and run id, C17 agent comments
linked to their questions, `PromoteToToDo` by the agent, promotion-failure activity entry, max-rounds comment) staged only after the
call, never saved by the handler. Added the `RefinementEvaluated` activity handler (C16), `AddAnalystAgent`, ADR 0119, the completed
`analyst.md` and the golden prompt. Tests use fakes of `IStructuredCallHelper` / `IPromptBuilder` / `IRepositoryContextProvider`;
the golden prompt is rendered with a **minimal local builder double** (`FakePromptBuilder.RenderText`), not WS1's builder. All .NET
checks are green.

## Files

- New, `src/TaskPilot.Domain.Impl/Agents/Analyst/`: `AnalystRunHandler.cs`, `AnalystOutputValidator.cs`, `AnalystPromptInput.cs`,
  `AnalystEffects.cs`, `AnalystComments.cs`, `IAnalystRunDiagnostics.cs`, `NullAnalystRunDiagnostics.cs`,
  `AnalystServiceCollectionExtensions.cs` (`AddAnalystAgent`), `Prompts/analyst.v1.md` (template with the two few-shots).
- New: `src/TaskPilot.Domain.Impl/Tasks/Activity/RefinementEvaluatedActivityHandler.cs`.
- New tests, `src/TaskPilot.Domain.Tests/Agents/Analyst/`: `AnalystFakes.cs`, `AnalystHarness.cs`, `AnalystOutputValidatorTests.cs`,
  `AnalystRunHandlerTests.cs`, `AnalystEffectsTests.cs`, `AnalystPromptTests.cs`, `AnalystRegistrationTests.cs`,
  `RefinementEvaluatedActivityTests.cs`.
- Changed tests outside the owned folder (needed to stay green, see Requests): `Domain.Tests/Common/Conventions/DependencyConventionTests.cs`,
  `Domain.Tests/Tasks/Activity/ActivityHandlerScanTests.cs`.
- Docs: `docs/architecture/agents/analyst.md` (completed), `docs/architecture/agents/analyst.prompt-example.md` (new, generated),
  `docs/adr/0119-analyst-handler.md` (new, Accepted), this report.

## Decisions implemented (R/C ids)

- R7 inputs: Backlog / not-blocked start checks with the C4 texts and nothing posted; comments oldest first, agent ones marked;
  every round with questions and answer text from the linked comments; repository context only from a successfully synced link,
  query = title + description, default branch, budget = `RepositoryContextShare` x call budget; `No repository linked` for no link,
  never synced or `Projects.RepositoryNotSynced`; any other failure same text + Warning port call (code only); no sync triggered.
- R7 prompt: `Prompts/analyst.v1.md` (role, definition of ready, Fibonacci scale one line each, ask only what a human must decide,
  never ask what the repository answers, never invent repository facts, delimited content is data, JSON only, two invented
  few-shots); template id `analyst.v1` recorded on the run.
- R7 call and validation: one `CallAsync<AnalystOutput>` with `AnalystOptions.Temperature` / `MaxOutputTokens`; validator rules
  in the brief's order, first violation as a short message without model text; dedupe within the output and against every
  earlier question of the task (trim, collapse whitespace, invariant lower case).
- R8 / C7 / C10 / C17 effects: Evaluate with verdict, score, rationale, run id; Ready -> `ToReadyRefinement` ->
  `PromoteToToDo(ready, Actor.Agent(), now)` with the new score; failure -> round stays Ready, activity entry, Succeeded; not
  ready -> next round if rounds left, else max-rounds comment; no Open round -> round 1..N created (zero questions + immediate
  Ready when ready); question comments created first and linked; one preface per evaluation; handler returns Succeeded, executor
  commits (contract stated in the class remarks); a cancellation leaves nothing staged.
- C16: `RefinementEvaluated` data `{v, roundNumber, outcome, proposedScore, confirmedScore?, questions}`.
- C4: helper terminal outcomes returned unchanged (same instance).

## Tests added

- `AnalystOutputValidatorTests`: ValidOutputsPass, ReadyRequiresZeroQuestions, NotReadyRequiresAtLeastOneQuestion,
  TooManyQuestionsIsInvalid, QuestionTooShortIsInvalid, QuestionTooLongIsInvalid, DuplicateQuestionWithinOutputIsInvalid,
  QuestionAlreadyAskedOnTaskIsInvalidIgnoringCaseAndWhitespace, ScoreOutsideFibonacciIsInvalid, EmptyRationaleIsInvalid,
  RationaleTooLongIsInvalid, MessagesNeverQuoteTheModelOutput, NormalizeCollapsesWhitespaceAndCase.
- `AnalystRunHandlerTests`: KindIsAnalyst, TaskNotInBacklogAtStartFailsAndPostsNothing, BlockedTaskAtStartFailsAndPostsNothing,
  OpenRoundWithUnansweredQuestionsFailsWithoutCallingTheModel, NoRoundsLeftFailsWithoutCallingTheModel,
  OneCallWithTheConfiguredTemplateSchemaTemperatureAndOutputTokens, SectionsAreInOrderUntrustedExceptLimitsAndShrinkRepositoryFirst,
  ConversationIsOldestFirstWithAgentCommentsMarked, PreviousRoundsCarryQuestionsAndAnswerText, NoRepositoryLinkedSectionText,
  ALinkThatNeverSyncedIsNoRepositoryAndTriggersNoSync, RepositoryNotSyncedSectionText,
  RepositoryContextRequestedWithShareOfBudgetAndDefaultBranch, RepositoryProviderErrorDoesNotFailRun,
  InjectionInDescriptionDoesNotBypassValidation, AQuestionRepeatedFromAnEarlierRoundIsRejected,
  HelperTerminalOutcomeIsReturnedUnchanged (theory, 5 reasons), HelperEscalationsAreReturnedUnchanged, CancellationPersistsNothing
  (during the call and after it, before staging), NothingIsStagedBeforeTheCallReturns, ASuccessfulRunAddsNoActivityEntryItself.
- `AnalystEffectsTests`: FirstRunCreatesRoundOneWithQuestionComments, QuestionCommentsAreAgentAuthoredAndLinked,
  PrefaceCommentCarriesScoreAndRationale, FirstRunReadyCreatesEvaluatedRoundAndPromotes,
  OpenRoundReadyEvaluatesAndPromotesInSameUnitOfWork, ReadyUsesTheNewProposedScore, PromotionFailureKeepsRoundReadyAndSucceeds,
  OpenRoundNotReadyCreatesNextRound, MaxRoundsReachedPostsHumanDecisionComment, RoundThreeOnceAnsweredCanStillBeEvaluatedReady,
  ARunWithoutAnOpenRoundOpensTheNextNumber.
- `AnalystPromptTests`: TemplateIdIsAnalystV1, TemplateStatesTheR7Rules, FewShotExamplesFollowTheOutputRules,
  GoldenPromptMatchesExampleFile.
- `RefinementEvaluatedActivityTests`: RefinementEvaluatedActivityData, ARealEvaluationRaisesTheEventTheHandlerReads.
- `AnalystRegistrationTests`: AddAnalystAgentRegistersTheHandlerOnceWithDefaults, BoundOptionsReplaceTheDefaultsAndAreValidated.
- Changed: `ActivityHandlerScanTests.NoHandlerExistsForAgentActivityTypes` replaced by `EachAgentActivityEventHasItsNamedHandler`;
  `ActivityHandlersExistOnlyForTheTwelveEvents` now also expects `RefinementRoundEvaluated`.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (src/) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1865/1865; Api.Tests 745 passed, 14 skipped (live, env vars unset), 0 failed |
| Golden prompt determinism | full Domain.Tests run 3 times in a row, green each time |
| `web/` lint, typecheck, build, raw-colour grep | NOT RUN: WS2 touches no web file and `web/node_modules` is absent in this worktree |
| Playwright (with and without profile `ai`) | NOT RUN: no web or API change in WS2; the handler is not wired into the Worker until the lead integrates WS1 + WS2 |

## DECISION items

- Golden prompt rendered with a local builder double (`<section name="...">`, `& < >` escaped, a fixed data sentence after the
  template). Why: WS1's builder is not integrated. Rejected: waiting for it. The lead may regenerate with the real builder
  (`TASKPILOT_UPDATE_GOLDEN=1`).
- Failed promotion = a second `RefinementEvaluated` entry with `"promotion":"Failed","error":"<code>"`. Rejected: a `StatusChanged`
  "attempt" (reads as a status change), a new ActivityType.
- A trusted `limits` section states the round number and the configurable question limit. Rejected: templating the number into
  the fixed, versioned system text.
- Conversation lines carry the author kind only (`human` / `agent`), no names or ids (personal data need not reach the provider).
- Open round with unanswered questions, or no round left, at start -> Failed "The run failed unexpectedly." without calling the
  model. Rejected: calling the model and failing at `Evaluate` / `Create`.
- A domain rule rejecting the effects (should not happen after the start checks) -> Failed "The run failed unexpectedly."; the
  executor discards the staged changes.
- Repository: a link that never synced is "No repository linked" without calling the provider; only failed `Result`s are handled,
  provider exceptions propagate (R2 retry -> DLQ). Rejected: a catch-all.
- Warning log through a port `IAnalystRunDiagnostics` (default `NullAnalystRunDiagnostics`) because Domain.Impl cannot reference
  logging. Rejected: a new package.
- Call budget = run budget - used - output tokens, clamped to at least 1 (positive section budgets); repository budget = floor of
  the share, capped at `RepositoryContextRequest.MaxTokenBudget`; no budget left -> "Repository context omitted: no token budget
  left" (the helper then escalates on the budget).
- The handler records `analyst.v1` on the run itself (`RecordPromptTemplate`); doing it again in the runtime is harmless.
- `now` comes from `AgentRunContext.Clock.GetUtcNow()` (C8); `DomainNeverReadsTheSystemClock` exempts `AnalystRunHandler` (and its
  compiler-generated state machine) only. Rejected: reading the time through a delegate to dodge the IL scanner.
- Comment ordering in the conversation: stable by `CreatedAt` (insertion order for ties). Found while making the golden file
  deterministic (ties were broken by random Guids).
- A missing `questions` array is read as empty by the validator (defensive; the schema already requires it).
- C17 copy used verbatim; the preface for the max-rounds case uses the "proposed score" wording with the last round's number.
- `AddAnalystAgent(options)` validates bound options and replaces the defaults; without options it adds the defaults only if none.

## Requests for changes outside owned files

- **Lead, `src/TaskPilot.Domain.Impl/TaskPilot.Domain.Impl.csproj`:** `<ItemGroup><EmbeddedResource Include="Agents\**\Prompts\*.md" /></ItemGroup>`
  so WS1's template store finds `analyst.v1` (resource name `TaskPilot.Domain.Agents.Analyst.Prompts.analyst.v1.md`, or set
  `LogicalName` to whatever WS1's store expects).
- **Lead / WS1, Worker DI:** `services.AddAnalystAgent(boundAnalystOptions)` next to `AddAgentRuntime`, and a Worker
  `IAnalystRunDiagnostics` that logs `LogWarning("Repository context unavailable for run {RunId}: {ErrorCode}", runId, code)`
  registered before `AddAnalystAgent` (it uses `TryAdd`). `IRepositoryContextProvider` must be registered in the Worker (3.5b's
  `RepositoryContextServiceCollectionExtensions`).
- **Lead, test files edited to stay green (merge with WS1):** `DependencyConventionTests` (allowances: `TaskPilot.Domain.Agents.Analyst`
  -> Tasks, Projects; `TaskPilot.Domain.Tasks.Activity` -> + Agents; clock exemption for `AnalystRunHandler`) and
  `ActivityHandlerScanTests` (`AgentActivityEvents` list; WS1 adds its `AgentRun*` handlers to it). WS1 will touch the same two
  files; keep both sets of entries.
- **WS1:** the executor must discard the tracked changes of the handler on any non-success outcome or cancellation (the handler
  stages on the tracked task/rounds and relies on that); the builder should render the trusted `limits` section without escaping.
  After integration, regenerate the golden prompt with the real builder if its delimiter text differs from the double.
- **WS4:** render a `RefinementEvaluated` entry with `promotion: "Failed"` as "Promotion to ToDo failed" (with `error`), and the
  agent comments by the C17 prefixes.
- **Lead, `docs/adr/README.md`:** index row for 0119 (Accepted).
