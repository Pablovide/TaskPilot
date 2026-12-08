# WS3 - Task API: attachment removal, move refusal, assignment without note (agent: Codex)

Read `docs/orchestration/post-38-fixes/shared-rules.md` first (part of this brief), then `contract.md` (F2, F3 API part, F7,
C3-C6, C21). Work in the worktree Orca gave you (branched from `feat/post-38-fixes` after WS0 was integrated: the domain
commands `RemoveAttachment`, `ReturnToToDo`, `PromoteManually(Score?)`, optional context note, the storage port signatures and a
501 `RemoveAttachment` controller action already exist). ADR: 0142.

You run without anyone to ask. Do EVERY numbered item below in order; if one item cannot be done, write why in the report and
continue with the next. A report that lists only part of the work, or misses a named test, is sent back.

## You OWN (exclusive)

- `src/TaskPilot.Domain.Impl/Tasks/**` (TaskCommands: Move, PromoteManually call, Assign; the attachment remove service),
  `src/TaskPilot.Domain.Impl/Agents/Handover/AgentHandoverService.cs` (F7 only), the memory provider's hand-over block in
  `src/TaskPilot.Domain.Impl/Agents/Memory/**` (F7 only), the activity mapping for `AttachmentRemoved`.
- `src/TaskPilot.Api/Controllers/Tasks/AttachmentsController.cs` (replace the 501), the Tasks controllers for Move/Assign request
  handling, a new hosted service `src/TaskPilot.Api/Hosting/AttachmentOrphanCleanup.cs` (or the folder where hosted services
  live today), its registration line (the lead reconciles DI).
- `src/TaskPilot.Infrastructure.Impl/**/Storage/**` (the attachment storage implementation: `DeleteAsync`, `ListKeysAsync`).
- Tests: `src/TaskPilot.Domain.Tests/**` and `src/TaskPilot.Api.Tests/**` for the above (Infrastructure tests live where the
  storage tests live today).
- ADR 0142, `docs/orchestration/post-38-fixes/ws3-report.md`. Docs you need changed elsewhere: request them.

## Work (in order)

1. **RemoveAttachment (F2, C5).** Service: access -> If-Match (428/412) -> archived -> domain `RemoveAttachment` -> save ->
   after a successful commit delete the stored file; on delete failure log Warning `AttachmentFileDeleteFailed` (ids only) and
   still answer 204. Never delete before the commit. Controller: DELETE route, 204.
2. **Orphan cleanup (C5).** Hosted service on Api start: list storage keys, delete keys that have no `Attachments` row and are
   older than 10 minutes; idempotent; Information log with the count; failures logged, never crash startup.
3. **Move (F3, C3, C4).** `TaskCommands.Move`: `ReturnToToDo` mapping (WS0 added the enum case; keep it), `PromoteManually` with
   an optional score (C3: drop the TaskCommands-level `ScoreRequired` check, the domain decides), active run check
   (`Tasks.AgentRunActive`) in the C4 order for status changes only (same-column reorder not refused).
4. **Assignment without note (F7, C6).** AgentHandoverService: no note required, no "First assignment" placeholder; the human
   Reassign path: no note required. Memory hand-over block: `Note:` only when present. Escalation hand-back unchanged.
5. **ADR 0142** "Attachment file deleted after commit, orphan cleanup on start; Move refused while an agent run is active".

## Tests you must add (named; drop the underscores, CA1707)

Domain.Tests:
- `RemoveAttachment_DeletesFileOnlyAfterCommit`
- `RemoveAttachment_CommitFails_FileNotDeleted`
- `RemoveAttachment_FileDeleteFails_StillSucceeds_LogsWarning`
- `RemoveAttachment_Unknown_ReturnsAttachmentNotFound`
- `RemoveAttachment_ArchivedProject_ReturnsArchived`
- `Move_StatusChange_WithActiveRun_ReturnsAgentRunActive` (theory over Queued and Running, Analyst and Pipeline)
- `Move_Reorder_WithActiveRun_IsAllowed`
- `Move_DoingToToDo_CallsReturnToToDo`
- `Move_DoneToBacklog_Reopens`
- `Move_BacklogToToDo_WithoutScore_TaskHasScore_Succeeds`
- `Move_BacklogToToDo_WithoutScore_NoScore_ReturnsScoreRequired`
- `Move_PreCheckOrder_ArchivedBeforeAgentRunActive`
- `Handover_WithoutContextNote_Succeeds`
- `Handover_FirstAssignmentToAgent_WritesNoPlaceholderNote`
- `Reassign_HumanToHuman_WithoutNote_Succeeds`
- `Memory_HandoverBlock_WithoutNote_OmitsNoteLine`
- `Memory_HandoverBlock_WithNote_PrintsNote`
- `Activity_AttachmentRemoved_HasFileName`
Infrastructure (where storage tests live):
- `OrphanCleanup_DeletesKeysWithoutRow`
- `OrphanCleanup_KeepsKeysWithRow`
- `OrphanCleanup_KeepsKeysYoungerThanTenMinutes`
- `OrphanCleanup_IsIdempotent`
- `Storage_DeleteMissingKey_IsNoOp`
Api.Tests:
- `RemoveAttachment_Returns204_AndAttachmentGone`
- `RemoveAttachment_WithoutIfMatch_Returns428`
- `RemoveAttachment_StaleIfMatch_Returns412`
- `RemoveAttachment_Unknown_Returns404AttachmentNotFound`
- `RemoveAttachment_NoProjectAccess_Returns404`
- `MoveTask_ActiveRun_Returns409AgentRunActive`
- `MoveTask_DoneToToDo_Returns200`
- `AssignTask_WithoutContextNote_Succeeds` (human reassign and agent hand-over)
