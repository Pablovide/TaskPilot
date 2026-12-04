# WS3 - Repository file reader, proposal and summaries API, run fields (agent: Codex)

Read `docs/orchestration/agent-pipeline/shared-rules.md` first: it is part of this brief, including section 0 (never ask, never
prompt, never push) and the report format (state your Codex version and mode). Work in the worktree Orca gave you (branched from
`feat/agent-pipeline` after WS0 was integrated). ADR: 0132. Lesson of 3.5b and 3.6: a first pass that lacks the named tests or the
ADR is sent back. EVERY test below and ADR 0132 are deliverables, as much as the code.

## You OWN (exclusive)

- `src/TaskPilot.Infrastructure.Impl/Git/Files/**` (new): `RepositoryFileReader : IRepositoryFileReader` (C11) over the 3.5b
  clone store with LibGit2Sharp, READ-ONLY (lookup commit, tree entry, blob; never checkout, commit, index, fetch, push, or any
  write); exclusions through the existing `RepositoryExclusions`; registration in the Worker's infrastructure DI extension
  (`AddGit...` or a new `AddRepositoryFileReader`, Worker only; the lead reconciles Program.cs).
- Read stores and queries: `AgentRunQueries` / `AgentRunsController` / `Api/Contracts/Agents/**` mappings for the additive run
  fields (C20: profile, reviewCycles, nextStage, baseCommit, branch, stages with detail on GetAgentRun only, implementer detail
  without search/replace/content); `GetAgentRunProposal` (C20, 404 `Agents.ProposalNotFound`); `DownloadAgentRunProposalPatch`
  (C21: `text/x-diff; charset=utf-8`, `Content-Disposition: attachment; filename="TP-<n>-run-<8 hex>.diff"`,
  `X-Content-Type-Options: nosniff`, the 3.4 download helpers); `TaskMemoryController` ListTaskSummaries (newest first, contract
  paging) and AddTaskSummary (human author, outcome required, body 1-4000, 201, no If-Match; append-only); new application
  services in `Domain.Impl/Agents/Runs/**` and `Domain.Impl/Agents/Memory/TaskSummaryCommands.cs` /
  `TaskSummaryQueries.cs` (WS1 owns other files in Memory/). `BoardReadStore` + board read model: `activeRun.nextStage`,
  `activeRun.reviewCycles` (C20, C26). Project access through the guard everywhere; 404 for inaccessible.
- Tests in `src/TaskPilot.Api.Tests/Infrastructure/Git/Files/**`, `Api.Tests/Http/**` for your endpoints,
  `Domain.Tests/Agents/Runs/**` for your services.
- ADR 0132 (read-only file reader and proposal/summary API), `docs/orchestration/agent-pipeline/ws3-report.md`.

NOT yours: domain contracts and docs/api (WS0 did them; request changes), AssignTask (WS1), pipeline (WS2), web (WS4).

## Tests you must add (named; every one is required)

Infrastructure (local LibGit2Sharp repositories created in temp folders by the test, deleted after):
`FileReader_ResolveBase_DefaultBranchHead`, `FileReader_ResolveBase_WorkingBranchHead_WhenPresent`,
`FileReader_ResolveBase_NoClone_RepositoryNotSynced`, `FileReader_Read_BlobAtCommit_NotWorkingTree`,
`FileReader_Read_MissingPath_Missing`, `FileReader_Read_OverSize_TooLarge`, `FileReader_Read_Binary_Binary`,
`FileReader_Read_ExcludedSecretOrVendored_Excluded`, `FileReader_Read_Traversal_Invalid`, `FileReader_NeverWrites` (the
repository's HEAD, index and refs are unchanged after reads).
Api / services:
`GetAgentRun_ExposesStagesProfileCyclesNextStageBaseCommit`, `GetAgentRun_ImplementerDetail_OmitsSearchReplaceContent`,
`ListTaskAgentRuns_StagesWithoutDetail`, `GetAgentRunProposal_Returns200_WithFilesAndDiff`,
`GetAgentRunProposal_NoProposal_404_ProposalNotFound`, `DownloadPatch_Headers_ContentTypeDispositionNosniff`,
`DownloadPatch_Body_IsStoredPatchUtf8NoBom`, `DownloadPatch_NoProposal_404`, `DownloadPatch_NoAccess_404`,
`ListTaskSummaries_NewestFirst_Paged`, `AddTaskSummary_Human_201`, `AddTaskSummary_EmptyOrTooLong_400`,
`AddTaskSummary_OutcomeRequired_400`, `AddTaskSummary_NoAccess_404`, `Board_ActiveRun_NextStageAndReviewCycles`,
plus the parity tests (runtime-vs-contract 67, authorization parity, ProjectAccessCoverage) green with the 501 removed from your
operations.
