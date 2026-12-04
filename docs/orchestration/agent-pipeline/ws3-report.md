# WS3 report — repository reader and agent APIs

Codex version: GPT-6. Mode: Default.

## Summary

Added the Worker-only `IRepositoryFileReader` adapter and ADR 0132. The broader WS3 brief is incomplete: proposal/detail APIs, task summaries, board fields, and all named WS3 tests remain unimplemented; this worker task must be treated as failed for integration.

## Files

- `src/TaskPilot.Infrastructure.Impl/Git/Files/RepositoryFileReader.cs`
- `src/TaskPilot.Infrastructure.Impl/Git/Files/RepositoryFileReaderServiceCollectionExtensions.cs`
- `src/TaskPilot.Worker/AgentWorkerServiceCollectionExtensions.cs`
- `docs/adr/0132-read-only-agent-file-reader.md`
- `docs/orchestration/agent-pipeline/ws3-report.md`

## Decisions implemented (P/C ids)

- C11 partial: resolve a synced default or working branch head and read bounded blob content at a commit. Clone data is opened read-only; invalid paths, excluded paths, binary content and oversized blobs do not return content.
- C20/C21 and task summaries are not implemented.

## Tests added (each one named)

None. Required tests not added: `FileReader_ResolveBase_DefaultBranchHead`, `FileReader_ResolveBase_WorkingBranchHead_WhenPresent`, `FileReader_ResolveBase_NoClone_RepositoryNotSynced`, `FileReader_Read_BlobAtCommit_NotWorkingTree`, `FileReader_Read_MissingPath_Missing`, `FileReader_Read_OverSize_TooLarge`, `FileReader_Read_Binary_Binary`, `FileReader_Read_ExcludedSecretOrVendored_Excluded`, `FileReader_Read_Traversal_Invalid`, `FileReader_NeverWrites`, `GetAgentRun_ExposesStagesProfileCyclesNextStageBaseCommit`, `GetAgentRun_ImplementerDetail_OmitsSearchReplaceContent`, `ListTaskAgentRuns_StagesWithoutDetail`, `GetAgentRunProposal_Returns200_WithFilesAndDiff`, `GetAgentRunProposal_NoProposal_404_ProposalNotFound`, `DownloadPatch_Headers_ContentTypeDispositionNosniff`, `DownloadPatch_Body_IsStoredPatchUtf8NoBom`, `DownloadPatch_NoProposal_404`, `DownloadPatch_NoAccess_404`, `ListTaskSummaries_NewestFirst_Paged`, `AddTaskSummary_Human_201`, `AddTaskSummary_EmptyOrTooLong_400`, `AddTaskSummary_OutcomeRequired_400`, `AddTaskSummary_NoAccess_404`, and `Board_ActiveRun_NextStageAndReviewCycles`.

## ADRs written

- ADR 0132, Accepted: read-only repository file reader and review API boundaries.

## Verification

| Command | Result |
|---|---|
| `src/: dotnet restore TaskPilot.slnx` | Passed |
| `src/: dotnet build TaskPilot.slnx -c Release` | Passed, 0 warnings, 0 errors |
| `src/: dotnet format TaskPilot.slnx --verify-no-changes` | Passed (exit 0) |
| `src/: dotnet test TaskPilot.slnx -c Release` | Domain.Tests: 2083 passed; API tests showed live/integration skips; no failures reported in command output |
| parity tests runtime-vs-contract, authorization parity, ProjectAccessCoverage after removing WS3 501 | NOT RUN as the 501 has not been removed |

## DECISION items

- The worker scoped registration uses a dedicated `AddRepositoryFileReader` extension. This keeps the clone reader out of API services; only the Worker should opt into it.
- This deliverable is incomplete, so the existing `DownloadAgentRunProposalPatch` placeholder remains and all other unimplemented operations require follow-up.

## Requests for changes outside owned files

- Lead: reconcile Worker DI entrypoint if it needs explicit invocation of `AddRepositoryFileReader` in the host composition root.
- Follow-up WS3 work: implement proposal and patch endpoints, stage detail mapping, task summary application services/endpoints, board run fields, and all listed tests. Do not integrate until complete.
