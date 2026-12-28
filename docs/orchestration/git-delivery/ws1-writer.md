# WS1 - Writer (agent: Claude Code)

Read `docs/orchestration/git-delivery/shared-rules.md`, `contract.md` (G4, G6, C2, C4, C8, C11-C16), `spike-report.md` and `ws0-report.md` first; they are part of this brief. Then ADRs 0107, 0108, 0110, 0130,
0165. ADR: 0166 (network and ref safety of the push; test hosts). WS2, WS3 and WS4 work in parallel against the same ports.

## You OWN

- `src/TaskPilot.Infrastructure.Impl/Git/**`, `src/TaskPilot.Domain.Impl/Agents/Deliveries/DeliveryChangeBuilder.cs`, `src/TaskPilot.Domain.Impl/Agents/Pipeline/Edits/**` and the few lines of
  `PipelineRunHandler.cs` that pass the CI rule; their tests (`Api.Tests/Infrastructure/Git/**`, `Domain.Tests/Agents/Pipeline/**`, `Domain.Tests/Agents/Deliveries/DeliveryChangeBuilder*`).
- `docs/architecture/git.md`, ADR 0166, header notes of 0107, 0108, 0110, 0130, 0132.
- Not yours: consumer, services, pull request clients (WS3, WS2). Your registrations go into your own extension method.

## Work

1. `IDeliveryChangeBuilder` (C14) and `IRepositoryWriter` (push, read head) on the spike's types. All "must still build" points of the spike report, C16 included.
2. Tree from the object database: modes kept, new files 100644, a path whose parent is a symlink, submodule or file is refused, empty folders disappear by themselves.
3. Commit of G4 with C4 and UTC dates. The callback that saves the id is awaited before anything is sent; when it fails nothing is pushed.
4. Options `Git__PushTimeoutSeconds` (120, 1..600) and `Git__CommitEmail` (validated, one address, no angle brackets or control characters).
5. CI rule: with agent push enabled `EditSet` refuses the paths as edit feedback; with push off the behaviour and every prompt stay byte-identical. The writer checks again. The handler reads the
   switch from the project's link when the run starts; a switch turned on meanwhile is caught by the builder.
6. `Git__TestHosts` (G9). Exact `host:port` entries, the path of the test CA, and the API base addresses of the three fakes. Effective only in Development; any other environment refuses to
   start when it is set (Api and Worker); a warning at start; not in `.env.example`. For exactly those entries it skips the address filter, trusts that CA (chain and host name still
   checked) and lets the URL policy accept the host. Every other host keeps every check. Give WS2 a small internal contract (API base address and message handler by host); write
   it first, commit it early on your branch, and describe it in your report. WS2 works against the port text of `ws0-report.md` and gets joined at the merge.
7. git.md: write path, sequence diagram, failure table, threat notes with the CI risk of G6.

## Tests (named; a report that misses one is sent back)

Writer, against `GitHttpServer`: `PushCreatesANewBranch`, `PushAddsACommitToAnExistingBranch`, `AMovedBranchIsAConflict`, `ARaceDuringThePushIsAConflict`, `AProtectedBranchIsPushRejected`,
`ACrashAfterThePushDoesNotCreateASecondCommit`, `TheCommitIdIsSavedBeforeThePush`, `AFailedSaveOfTheIdPushesNothing`, `TheCommitIdIsDeterministic`, `FileModesAreKept`, `CrlfIsKept`,
`AByteOrderMarkIsKeptOrRefused`, `FilesAreCreatedAndDeleted`, `APathThroughASymlinkIsRefused`, `TheBaseMayBeOnlyInThePreviousClone`, `AGoneBaseIsReported`, `APatchMismatchPushesNothing`,
`ACiFileIsRefusedByTheWriter`, `TheDefaultBranchIsRefusedByTheWriter`, `APushTimesOut`, `AShutdownIsNotATimeout`, `NetworkErrorsAreRetriedTwice`, `UnauthorizedForbiddenAndMissingHaveTheirCodes`,
`ASyncWaitsForARunningPush`, `LeftoverWorkspacesAreDeleted`, `TheCommitMessageHasSubjectRunAndModel`.
Transport, hostile caller: `AFetchSessionCannotPush`, `AnotherRefIsRefused`, `TheDefaultBranchIsRefused`, `ADeleteIsRefused`, `ATagIsRefused`, `TwoCommandsAreRefused`, `AMalformedCommandListIsRefused`,
`APushNeverFollowsARedirect`, `ABlockedAddressIsRefusedForAPush` (with the real `PinnedConnector` handler), `AnOversizedAnswerIsRefused`.
Edits: `CiFilesAreRefusedOnlyWithAgentPush`, `CiRefusalReachesTheImplementerAsFeedback`, and the Minimal golden prompts unchanged.
Test hosts: `TestHostsStopTheStartOutsideDevelopment` (Api and Worker, theory over Production, Staging, empty), `TestHostsAllowOnlyTheExactEntry`, `TestHostsKeepTheCertificateCheck`, `WithoutTestHostsNothingChanges`.
Secrets: `TheTokenNeverLeavesTheAuthorizationHeader` (success and each failure: no log line, exception text or result has it).
