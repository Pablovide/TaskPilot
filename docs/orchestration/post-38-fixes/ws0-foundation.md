# WS0 - Foundation: domain, errors, activity types, API contract, ADRs (agent: Claude Code)

Read `docs/orchestration/post-38-fixes/shared-rules.md` first: it is part of this brief (section 0, shared rules, report). Then
`contract.md` (F1-F10 + C1-C24). Work in the worktree Orca gave you (branched from `feat/post-38-fixes`). You build what WS1
(F6 + analyst retry), WS2 (F8 + pipeline retry), WS3 (task API), WS4 (web) and WS5 (stub + E2E) consume in parallel right after
you. You write no application service logic, no controller logic, no handler, no screen. ADRs: 0135-0138.

## You OWN (exclusive)

- `src/TaskPilot.Domain.Contracts/Tasks/**`: TaskItem (`ReturnToToDo`, `ReturnToBacklog` from Done, `PromoteManually(Score?)`,
  `Reassign` with optional note, `RemoveAttachment`, `FlagBlocked` recording `SetByAgent`), `TaskTransitions`, `BoardDragCommand`,
  `BlockReason.SetByAgent`, `Reassignment.ContextNote` nullable, `AttachmentRemoved` event, `TaskErrors` (remove
  `ContextNoteRequired`), `ActivityType` appends 19-20 (C19).
- `src/TaskPilot.Domain.Contracts/Agents/**` for: `AgentRun.Trigger` / `RetryOf` / `AgentRunTrigger` / `Queue` parameters and
  `AgentRunQueued` fields (C8), `AgentErrors.RunNotRetryable`, `TaskErrors.AgentNotAssigned` (C18), `RefinementRound.Supersede`,
  `SupersededAt`, `StartedByRetry`, the `Create` cap rule (C9), `AnalystOptions.MaxManualRounds` + validation,
  `PipelineOptions.WholeFileMaxBytes` and `ImplementerTimeoutSeconds` (C12, C16; values and validation only, WS2 uses them),
  `AgentRunReasons.ProviderTimeout` (C15) and the new text of `TaskNotInBacklog` (C11).
  NOT yours in Agents: `Agents/Llm/**` (EditKind, schemas, golden files: WS2).
- `src/TaskPilot.Infrastructure.Impl/Persistence/Configurations/**` that your new fields need (BlockedByAgent, Reassignment note
  nullable, AgentRun Trigger/RetryOf, RefinementRound SupersededAt/StartedByRetry). The lead writes the migration and
  regenerates `db/init/010-schema.sql` after you; read models in `Infrastructure.Impl/Queries/**` only where a compile break or a
  new DTO field (blocked.setByAgent, run trigger/retryOf/failureDetail placeholder) needs it.
- `src/TaskPilot.Api/Contracts/**` DTO records (request/response shapes), and two controller actions that return
  `NotImplementedYet()` with the correct route, verb and authorization attributes so runtime-vs-contract parity is 69/69:
  `RemoveAttachment` (AttachmentsController) and `RetryAgentRun` (the agent runs controller). WS3 and WS2 implement them.
  The QueueAnalystRun optional body `{ mode }` DTO (WS1 wires it).
- Every caller you break: fix minimally (e.g. `PromoteManually` callers pass the score as before; `Reassign` callers unchanged;
  `RefinementRound.Create` callers pass the new arguments with today's behaviour; `TaskCommands` Move gets the
  `ReturnToToDo` case mapped to `task.ReturnToToDo` so the enum is handled, nothing else).
- Tests: `src/TaskPilot.Domain.Tests/**` for all of the above; `src/TaskPilot.Api.Tests/**` parity/contract/schema tests your
  changes touch (authorization parity list: both new operations ProjectAccess).
- `docs/api/**` (tasks.yaml, agents.yaml, components, conventions.md error table, dist bundle), the JSON fixture
  `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`, `docs/domain/domain-model.md`, `docs/domain/activity.md`,
  `docs/domain/rule-coverage.md`, `docs/db/schema.md`, `docs/architecture/state-machines/task-status.md` (diagram + table, C2),
  `docs/architecture/state-machines/refinement-round.md` (Supersede, chain/total caps), ADRs 0135-0138 and the header line of
  superseded ADRs (0016, 0040, 0069 as needed), `docs/orchestration/post-38-fixes/ws0-report.md`.

NOT yours: TaskCommands beyond the enum case, AgentHandoverService, memory provider (WS3); analyst queuer/handler/effects/
refinement commands (WS1); pipeline handler, EditSet, Llm, choreography, retry service (WS2); `web/**` (WS4); stub and specs (WS5);
migrations, `db/init/*`, Program.cs, docs/adr/README.md (lead: list the index rows you need).

## Work

1. **Transitions (F3, C2, C3).** `ReturnToToDo(Actor by, now)` from Doing/Review/Done (Done clears `ResolvedAt`; block, assignee,
   score, branch kept; raises the same status-change event `MoveTo` raises); `ReturnToBacklog` from Done (clears `ResolvedAt`);
   `PromoteManually(Score?)` with `Tasks.ScoreRequired`; `TaskTransitions.ForDrag` per the C2 table; `BoardDragCommand.ReturnToToDo
   = 6`.
2. **Attachments (F2, C5).** `RemoveAttachment` -> `Result<Attachment>`, `AttachmentRemoved` event, `ActivityType.AttachmentRemoved
   = 19`. Storage port: add `ListKeysAsync` and confirm a `DeleteAsync` exists on `IAttachmentStorage` (signature only; WS3
   implements). Contract: DELETE operation, If-Match required, 204, 404/409/412/428.
3. **Optional context note (F7, C6).** Domain + Reassignment nullable + error removed + contract (`contextNote` optional,
   `deprecated: true`, 400 rules removed, description says why).
4. **Block author (C7).** `BlockReason.SetByAgent`, contract `blocked.setByAgent`.
5. **Run trigger and analyst retry domain (F4, C8, C9).** `AgentRunTrigger`, `AgentRun.Queue` parameters with validation (Pipeline
   retry needs `RetryOf`), `RefinementRound.Supersede`, `StartedByRetry`, cap rule, `AnalystOptions.MaxManualRounds`.
   `ActivityType.AgentRunRetried = 20`. Contract: QueueAnalystRun optional body `{ mode: normal|retry }` with the C9 409 order;
   `RetryAgentRun` with the C10 order, body, 202; AgentRun DTO `trigger`, `retryOf`, `failureDetail` (C15; nullable, filled by WS2).
6. **Errors (C18).** `Agents.RunNotRetryable`, `Tasks.AgentNotAssigned`; `Tasks.ContextNoteRequired` removed; conventions.md rows.
7. **Contract mechanics.** Re-bundle as `docs/api/README.md` says (`npx @redocly/cli@latest lint docs/api/openapi.yaml`, bundle to
   `docs/api/dist/openapi.bundled.yaml`, JSON fixture with `--ext json` copied to
   `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`); lint 0 errors 0 warnings; parity 69/69.
8. **ADRs.** 0135 "Tasks move back to ToDo or Backlog from any status; Done can be reopened" (supersedes 0016; amends the
   transition table of 0069 / 0015 lineage and restates ADR 0017 for backward moves; active-run refusal C4);
   0136 "Attachment removal and stored-file lifecycle" (domain + contract part of F2/C5; WS3 adds an implementation note in 0142);
   0137 "Assignment without a context note" (supersedes the note rule of 0040 and the 3.1/3.7 reassignment rules; deviation from
   report requirement 8a); 0138 "Manual agent retries: run trigger, analyst round caps and round supersede, block author"
   (C7-C10 domain/contract part).

## Tests you must add (named; a report without them is sent back)

Domain.Tests:
- `ReturnToToDo_FromDoingReviewDone_MovesToToDo_KeepsScoreAssigneeBlock` (theory over the three sources)
- `ReturnToToDo_FromDone_ClearsResolvedAt`
- `ReturnToToDo_FromBacklogOrToDo_IsInvalidTransition`
- `ReturnToToDo_WhileBlocked_IsAllowed`
- `ReturnToBacklog_FromDone_ReopensAndClearsResolvedAt`
- `ReturnToBacklog_WhileBlocked_IsAllowed`
- `PromoteManually_WithoutScore_WhenTaskHasScore_KeepsScore`
- `PromoteManually_WithoutScore_WhenTaskHasNoScore_FailsScoreRequired`
- `PromoteManually_WithScore_ReplacesScore`
- `ForDrag_CoversEveryPairOfTheC2Table` (theory: all 25 pairs, command or InvalidTransition)
- `Complete_StillOnlyFromReview`
- `Assign_OnDone_StillTaskClosed`
- `RemoveAttachment_Existing_RemovesAndRaisesAttachmentRemoved`
- `RemoveAttachment_Unknown_FailsAttachmentNotFound`
- `RemoveAttachment_OnDoneTask_IsAllowed`
- `Reassign_WithoutContextNote_Succeeds_StoresNullNote`
- `Reassign_WithContextNote_StoresTrimmedNote`
- `Reassign_HumanToAgent_WithoutInstruction_StillFailsInstructionRequired`
- `Reassign_WithoutBranch_StillFailsWorkingBranchRequired`
- `FlagBlocked_ByAgent_SetsSetByAgent` and `FlagBlocked_ByHuman_SetByAgentFalse`
- `Queue_RetryTrigger_PipelineWithoutRetryOf_Fails`
- `Queue_RetryTrigger_RaisesAgentRunQueuedWithTriggerAndRetryOf`
- `Supersede_OpenRound_SetsNeedsAnotherRoundAndSupersededAt`
- `Supersede_NotOpen_FailsNotOpen`
- `Create_NormalRound_ChainAtMaxRounds_FailsMaxRoundsReached`
- `Create_RetryRound_ChainAtMaxRounds_Succeeds_StartedByRetry`
- `Create_AnyRound_TotalAtMaxManualRounds_FailsMaxRoundsReached`
- `AnalystOptions_MaxManualRoundsBelowMaxRounds_Invalid`
- `PipelineOptions_WholeFileMaxBytesAndImplementerTimeout_Validated`
- `ActivityType_AppendedValues_AttachmentRemoved19_AgentRunRetried20`
- one test per new error code: `AgentErrors_RunNotRetryable_IsConflict`, `TaskErrors_AgentNotAssigned_IsConflict`, and
  `TaskErrors_ContextNoteRequired_Removed` (reflection: no such field).
Api.Tests: contract/parity tests green at 69 operations (runtime-vs-contract, authorization parity with both new operations as
ProjectAccess), fixture up to date, schema tests touched by the DTO changes.

## Extra commands

redocly lint 0/0 and bundle without diff after your last edit; every test green.
