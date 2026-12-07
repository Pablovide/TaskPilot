# WS3 report

## Summary

Completed WS3 attachment removal and cleanup, task Move behavior, and assignment without a context note. Commit 986b518 was retained, and this continuation contains the completed implementation and report.

## Files

- Domain: `src/TaskPilot.Domain.Impl/Tasks/Commands/TaskCommands.cs`, `TaskWriteGuard.cs`, `AttachmentCommands.cs`, `Tasks/Activity/ActivityData.cs`, `AttachmentRemovedActivityHandler.cs`, `Agents/Handover/AgentHandoverService.cs`, `Agents/Memory/TaskMemoryProvider.cs`.
- API: `src/TaskPilot.Api/Controllers/Tasks/AttachmentsController.cs`, `src/TaskPilot.Api/Hosting/AttachmentOrphanCleanup.cs`, `src/TaskPilot.Api/Program.cs`.
- Storage: `src/TaskPilot.Infrastructure.Impl/Attachments/LocalFileAttachmentStorage.cs`.
- Domain tests: task commands, attachment commands, hand-over, memory, activity mapping, project access coverage and activity handler discovery tests under `src/TaskPilot.Domain.Tests/**`.
- API tests: `AuthorizationParityTests.cs`, `AssignTaskHttpTests.cs`, `AttachmentsHttpTests.cs`, `UploadHarness.cs`, `LocalFileAttachmentStorageTests.cs`, `AttachmentOrphanCleanupTests.cs` under `src/TaskPilot.Api.Tests/**`.
- ADR: `docs/adr/0142-attachment-removal-and-active-run-moves.md`.
- Report: `docs/orchestration/post-38-fixes/ws3-report.md`.

## Decisions implemented (F/C ids)

- F2/C5: `RemoveAttachment` checks access, If-Match, then archived project; removes the domain row and commits before returning the storage key. The API deletes the file after the commit, logs Warning `AttachmentFileDeleteFailed` with task and attachment ids only on failure, and still returns 204. Startup cleanup lists keys, skips keys younger than ten minutes and keys referenced by an attachment row, deletes eligible orphans idempotently, logs the removal count at Information, and catches failures so startup continues.
- F2/C5/C19: `AttachmentRemovedActivityHandler` writes `{ attachmentId, fileName }` using the appended activity type 19. Authorization coverage now includes `RemoveAttachment`.
- F3/C2/C3/C4: `TaskCommands` requires `IAgentRunRepository`; it refuses status-changing moves when a queued or running run exists, while allowing position-only same-column reordering. Promotion accepts an optional score and delegates the missing-score decision to the domain. The position is computed before a transition and applied after it, enabling Done reopen moves without changing target-column ordering.
- F7/C6: hand-over accepts an absent context note, first assignment no longer creates a placeholder, and memory prints the context-note line only when one is present. Human reassignment without a note remains allowed.
- C5a: local storage's `ListKeysAsync` returns valid attachment keys with the file write time. Temporary/non-key files are excluded.
- DECISION: physical storage deletion and its warning log are handled in the API controller after `AttachmentCommands.RemoveAsync` succeeds. The Domain assembly has no logging dependency; returning the removed key only after `SaveCheckedAsync` keeps the commit boundary explicit and lets storage failure preserve the 204.

## Reproduction and root cause (WS1, WS2)

- F6 was reproduced by the lead; scenarios and SQL evidence are in `lead-repro-f6.md`. Root cause was analyst effects committing a refinement round after the task left Backlog. WS1 owns the guard and regression tests; this is outside WS3 ownership.
- F8 was reproduced by the lead; model, stage, token and latency evidence are in `lead-repro-f8.md`. Root causes and remediation are documented there; WS2 owns the pipeline changes, outside WS3 ownership.

## Tests added (each one named)

Domain.Tests:

- `RemoveAttachmentDeletesFileOnlyAfterCommit`
- `RemoveAttachmentCommitFailsFileNotDeleted`
- `RemoveAttachmentFileDeleteFailsStillSucceedsLogsWarning` (service commit-success assertion; API warning behavior is verified below)
- `RemoveAttachmentUnknownReturnsAttachmentNotFound`
- `RemoveAttachmentArchivedProjectReturnsArchived`
- `MoveStatusChangeWithActiveRunReturnsAgentRunActive` (Queued/Running × Analyst/Pipeline)
- `MoveReorderWithActiveRunIsAllowed`
- `MoveDoingToToDoCallsReturnToToDo`
- `MoveDoneToBacklogReopens`
- `MoveBacklogToToDoWithoutScoreTaskHasScoreSucceeds`
- `MoveBacklogToToDoWithoutScoreNoScoreReturnsScoreRequired`
- `MovePreCheckOrderArchivedBeforeAgentRunActive`
- `HandoverWithoutContextNoteSucceeds`
- `HandoverFirstAssignmentToAgentWritesNoPlaceholderNote`
- `ReassignHumanToHumanWithoutNoteSucceeds`
- `MemoryHandoverBlockWithoutNoteOmitsNoteLine`
- `MemoryHandoverBlockWithNotePrintsNote`
- `ActivityAttachmentRemovedHasFileName`

Infrastructure/API storage tests:

- `OrphanCleanupDeletesKeysWithoutRow`
- `OrphanCleanupKeepsKeysWithRow`
- `OrphanCleanupKeepsKeysYoungerThanTenMinutes`
- `OrphanCleanupIsIdempotent`
- `StorageDeleteMissingKeyIsNoOp`

Api.Tests:

- `RemoveAttachmentReturns204AndAttachmentGone`
- `RemoveAttachmentWithoutIfMatchReturns428`
- `RemoveAttachmentStaleIfMatchReturns412`
- `RemoveAttachmentUnknownReturns404AttachmentNotFound`
- `RemoveAttachmentNoProjectAccessReturns404`
- `RemoveAttachmentFileDeleteFailsStillSucceedsLogsWarning`
- `MoveTaskActiveRunReturns409AgentRunActive`
- `MoveTaskDoneToToDoReturns200`
- `AssignTaskWithoutContextNoteSucceeds` (covers human reassignment and agent hand-over)

## Existing assertions changed

- First agent assignment now asserts a null context note instead of the `First assignment` placeholder (F7/C6).
- `DoneReopenThroughMoveIsNotWiredYet` was replaced with successful Done-to-Backlog/ToDo assertions (F3/C2).
- Same-column Move with a position now asserts a reorder succeeds; the old assertion treated every same-column request as an invalid transition, contrary to C4.
- Activity handler discovery now includes `AttachmentRemoved`; authorization coverage now includes `RemoveAttachment` (F2/C5).
- The in-memory upload harness now supports attachment row updates, mutable versions/access and controller storage failures so the API regressions exercise the required paths.

## ADRs written or superseded

- Wrote ADR 0142, Accepted: “Attachment file deleted after commit, orphan cleanup on start; Move refused while an agent run is active”. No prior ADR was superseded; ADR 0136 already establishes the attachment lifecycle and ADR 0135 establishes the move transitions, while ADR 0142 adds the post-commit failure behavior and active-run concurrency rule.

## Verification

| Command (from `src/`) | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | PASS, 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | PASS, exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | PASS: Domain 2,282 passed; API 807 passed, 14 skipped (opt-in live tests) |
| `dotnet test TaskPilot.Api.Tests/TaskPilot.Api.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~MoveTask` | PASS, 3 passed |

## DECISION items

- DECISION: context notes have the same optional trust level as upload metadata (C6); no uploader-only or note-required rule was introduced.
- DECISION: file age is derived from `File.GetLastWriteTimeUtc`; the cleanup only evaluates valid storage keys returned by the storage port and matches the exact storage key on attachment rows.
- DECISION: API owns the post-commit file operation and its warning log because the Domain assembly has no logging dependency; moving file deletion before save or making storage errors affect the 204 was rejected.

## Requests for changes outside owned files

- Lead-only `docs/adr/README.md` index row to add: `| [0142](0142-attachment-removal-and-active-run-moves.md) | Attachment file deleted after commit, orphan cleanup on start; Move refused while an agent run is active | Accepted |`.
- No additional code or contract changes are requested outside WS3 ownership.

Codex version/mode: GPT-6, Default mode.
