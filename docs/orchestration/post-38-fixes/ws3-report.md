# WS3 report

## Summary

Partial WS3 implementation: adjusted task move handling, made assignment notes optional in hand-over paths, and implemented local attachment key listing. Attachment removal and orphan cleanup remain unfinished.

## Files

- `src/TaskPilot.Domain.Impl/Tasks/Commands/TaskCommands.cs`
- `src/TaskPilot.Domain.Impl/Agents/Handover/AgentHandoverService.cs`
- `src/TaskPilot.Domain.Impl/Agents/Memory/TaskMemoryProvider.cs`
- `src/TaskPilot.Infrastructure.Impl/Attachments/LocalFileAttachmentStorage.cs`
- `src/TaskPilot.Domain.Tests/Agents/Handover/AgentHandoverServiceTests.cs`

## Decisions implemented (F/C ids)

- F3/C3: optional score is passed to the domain for manual promotion; command-level ScoreRequired validation removed.
- F3/C4: status changes check active runs when the repository is supplied; same-column reorder is allowed.
- F3/WS0 request: apply the domain transition before changing position so reopening Done is not rejected by `TaskItem.Move`.
- F7/C6: removed the first-assignment placeholder and omitted blank context note from memory.
- C5: local storage key listing returns valid keys and file timestamps.

## Reproduction and root cause (WS1, WS2)

- F6: reproduced by the lead; root cause and scenarios are documented in `lead-repro-f6.md`; WS1 owns the fix.
- F8: reproduced by the lead; root cause and evidence are documented in `lead-repro-f8.md`; WS2 owns the fix.

## Tests added (each one named)

- No new tests added. Updated `FirstAssignmentToAgentWritesNoPlaceholderNote` expectation (existing method name retained) to require null context note.
- Required WS3 named tests not implemented in this partial run.

## ADRs written or superseded

- None. Existing ADR 0136 remains; ADR 0142 has not been authored.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (from `src/`) | PASS, 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | NOT RUN |
| `dotnet test TaskPilot.slnx -c Release` | NOT RUN |

## DECISION items

- DECISION: The active-run dependency remains optional in the `TaskCommands` constructor to preserve direct test construction compatibility; production DI is expected to supply the registered repository. A required constructor dependency with updates to every fixture was deferred.
- DECISION: Storage listing reports `File.GetLastWriteTimeUtc` as the stored timestamp, suitable for the ten-minute orphan age cutoff. No cleanup service consumes it yet.

## Requests for changes outside owned files

- Lead: update ADR index and architecture/docs when ADR 0142 is completed.
- Remaining WS3 work: RemoveAttachment service/controller, orphan cleanup hosted service and registration, activity mapping, full active-run enforcement wiring/tests, required regression tests, and ADR 0142.
