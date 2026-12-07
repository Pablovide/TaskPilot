# WS3 report — repository reader, proposal and summaries API

Codex version: GPT-6. Mode: Default.

## Summary

Completed the WS3 infra/API scope. The Worker reads repository blobs at a pinned clone commit without writing; run responses include C20 stage details only on GetAgentRun; proposal and safe UTF-8 patch downloads are ProjectAccess guarded; task summaries are append-only and paged; board active-run data includes next stage and review cycles.

## Files

- `src/TaskPilot.Infrastructure.Impl/Git/Files/RepositoryFileReader.cs` and `RepositoryFileReaderServiceCollectionExtensions.cs`
- `src/TaskPilot.Worker/AgentWorkerServiceCollectionExtensions.cs`
- `src/TaskPilot.Api/Contracts/Agents/AgentMappings.cs`
- `src/TaskPilot.Api/Controllers/Agents/AgentRunsController.cs` and `TaskMemoryController.cs`
- `src/TaskPilot.Domain.Impl/Agents/Runs/AgentRunQueries.cs`
- `src/TaskPilot.Domain.Impl/Agents/Memory/TaskSummaryCommands.cs` and `TaskSummaryQueries.cs`
- `src/TaskPilot.Domain.Impl/DomainServiceCollectionExtensions.cs`
- `src/TaskPilot.Domain.Impl/Projects/Access/ProjectAccessCoverage.cs`
- `src/TaskPilot.Infrastructure.Impl/Queries/BoardReadStore.cs`
- `src/TaskPilot.Api.Tests/Infrastructure/Git/Files/RepositoryFileReaderTests.cs`
- `src/TaskPilot.Api.Tests/Http/AgentApiHarness.cs` and `AgentApiHttpTests.cs`
- `src/TaskPilot.Api.Tests/Auth/AuthorizationParityTests.cs`
- `src/TaskPilot.Domain.Tests/Common/Conventions/DependencyConventionTests.cs`
- `src/TaskPilot.Domain.Tests/Projects/Access/ProjectAccessCoverageTests.cs`
- `docs/adr/0132-read-only-agent-file-reader.md`
- `docs/orchestration/agent-pipeline/ws3-report.md`

## Decisions implemented (P/C ids)

- C11: resolve the requested working branch when present, otherwise the synced default branch; read only bounded UTF-8 blobs from the commit tree and reuse `RepositoryExclusions`.
- C20: use the strict LLM JSON options to map stage details; implementer detail exposes only edit path/kind and never search, replace or content. List responses have null stage detail.
- C20/C21: retrieve proposals behind `ProjectAccessGuard`; missing proposal returns `Agents.ProposalNotFound`. Patch responses are UTF-8 without BOM, use the stored patch exactly, and set attachment disposition, `text/x-diff; charset=utf-8`, and `nosniff`.
- P4/C20: task summaries use the human caller as author, require body and outcome, are append-only, and list newest first with cursor paging.
- C20/C26: BoardReadStore maps `NextStage` and `ReviewCycles` into the active-run model.
- API tests use the shared HTTP harness with local domain aggregates. The board test verifies the read-model to API mapping; database query projection is additionally covered by the full suite's build and existing infrastructure coverage.

## Tests added (each one named)

All brief names are written in PascalCase because CA1707 forbids underscores.

- Infrastructure: `FileReaderResolveBaseDefaultBranchHead`, `FileReaderResolveBaseWorkingBranchHeadWhenPresent`, `FileReaderResolveBaseNoCloneRepositoryNotSynced`, `FileReaderReadBlobAtCommitNotWorkingTree`, `FileReaderReadMissingPathMissing`, `FileReaderReadOverSizeTooLarge`, `FileReaderReadBinaryBinary`, `FileReaderReadExcludedSecretOrVendoredExcluded`, `FileReaderReadTraversalInvalid`, `FileReaderNeverWrites`.
- API/services: `GetAgentRunExposesStagesProfileCyclesNextStageBaseCommit`, `GetAgentRunImplementerDetailOmitsSearchReplaceContent`, `ListTaskAgentRunsStagesWithoutDetail`, `GetAgentRunProposalReturns200WithFilesAndDiff`, `GetAgentRunProposalNoProposal404ProposalNotFound`, `DownloadPatchHeadersContentTypeDispositionNosniff`, `DownloadPatchBodyIsStoredPatchUtf8NoBom`, `DownloadPatchNoProposal404`, `DownloadPatchNoAccess404`, `ListTaskSummariesNewestFirstPaged`, `AddTaskSummaryHuman201`, `AddTaskSummaryEmptyOrTooLong400`, `AddTaskSummaryOutcomeRequired400`, `AddTaskSummaryNoAccess404`, `BoardActiveRunNextStageAndReviewCycles`.
- Updated and verified `AuthorizationParityTests` (67 runtime operations vs contract, authorization levels, and no pending implemented operations) and `ProjectAccessCoverageTests`.

## ADRs written

- ADR 0132, Accepted: read-only repository file reader and proposal/summary API boundaries.

## Verification

| Command | Result |
|---|---|
| `src/: dotnet build TaskPilot.slnx -c Release` | Passed, 0 warnings, 0 errors |
| `src/: dotnet format TaskPilot.slnx --verify-no-changes` | Passed, exit 0 |
| `src/: dotnet test TaskPilot.slnx -c Release` | Passed: Domain.Tests 2083/2083; Api.Tests 787 passed, 14 skipped, 0 failed |
| Targeted WS3/API parity tests | Passed: 44 passed, 0 failed |
| `git diff --check` | Passed |

## DECISION items

- Keep repository file-reader registration behind `AddRepositoryFileReader`, called by Worker runtime registration, so the API does not resolve clone storage.
- Stage outputs are parsed with `LlmJson.Options` so details follow the same strict, camelCase schema and enum/flags representation that writes the stage output.
- Proposal file line counts are derived from unified-diff additions/removals per path; the stored patch remains the download body.

## Requests for changes outside owned files

- None.
