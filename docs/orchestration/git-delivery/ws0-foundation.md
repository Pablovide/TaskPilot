# WS0 - Foundation (agent: Claude Code)

Read `docs/orchestration/git-delivery/shared-rules.md`, `contract.md` (G1-G3, G7, all C ids) and `spike-report.md` first; they are part of this brief. ADR: 0164 (agents deliver to Git;
supersedes 0009). After you, WS1 (writer), WS2 (pull requests), WS3 (flow) and WS4 (web) work in parallel on what you leave, so ports and contracts must be complete.

## You OWN

- `Domain.Contracts`: `Agents/Deliveries/**` (new), `Projects/Projects/RepositoryLink.cs` and `Project.cs` (AllowAgentPush), errors, `ActivityType`, `Common/Messaging` (message
  `DeliverAgentRun(deliveryId, attempt)`, its dispatcher port, `IPostCommitMessages.Add`), ids. The matching empty broker registration, so that the build is green.
- `Domain.Impl/Projects/Repositories/ProjectRepositoryService.cs` (switch in link and update), activity data builders for the two new types.
- Persistence: configuration, repository, the ONE migration `AgentDeliveries`, snapshot, `db/init/010-schema.sql` with the documented command. `docs/db` (schema.md), `docs/domain/domain-model.md`.
- API: `docs/api/**`, DTOs, controllers for the repository link, `RetryAgentRunDelivery` (501 until WS3 builds the service), removal of `ApproveAgentRunProposal`, fixture, parity tests.
- ADR 0164; header of 0009 "Superseded by 0164".

## Work

1. `AgentDelivery` as in G1, C3, C4, C7, C12: transitions return `Result`, invalid ones fail, every change raises the event. Include the frozen subject, the saved commit id, `PushedAt`,
   the automatic attempt count, staleness.
2. Pure rules used by both services and the Worker: branch rule, pre-checks of C6, retry rule of C9. Only the rules; WS3 calls them.
3. `AllowAgentPush` (G2): enabling without a stored credential is refused; a URL change or a cleared credential turns it off, also when the same request asks for `true` with a kept
   token that is dropped (new authority). Absent in an update request = unchanged; say so in the contract.
4. Ports, provider neutral, no LibGit2Sharp or HTTP type: `IRepositoryWriter` (input of G4 plus the known commit id and an async callback that saves the id before the push; result: pushed
   or already pushed with the id, or a failure code), `IPullRequestClient` (supports a host or not; ensure pull request: number, URL, or a failure code),
   `IAgentDeliveryRepository` (by id, by run, latest of a task, latest push of link + branch, stale ones).
5. API of G7. `delivery` on the run, `pullRequestUrl` + delivery status on the board card (mapped as null until WS3 fills them), `allowAgentPush`. Operation count stays 69.
6. Migration: table, CHECK constraints for status, failure code and status/data consistency, indexes, `AllowAgentPush` default false, activity types 0..24.

## Tests (named; a report that misses one is sent back)

`DeliveryStartsPendingWithTheFrozenSubject`, `DeliveryFollowsPendingPushedDelivered`, `DeliveryRefusesInvalidTransitions` (theory over every pair), `DeliveredWithoutPullRequestNeedsAnUnsupportedHost`,
`FailedPullRequestKeepsPushed`, `ConflictIsFinal`, `ManualRetryAddsAnAttemptAndResetsTheAutomaticCount`, `ThirdInterruptedAttemptFails`, `AStaleDeliveryIsNotInProgress`,
`CommitSubjectIsOneCleanLineOfAtMost72Characters`, `EnablingPushWithoutACredentialIsRefused`, `ChangingTheUrlTurnsPushOff`, `RemovingTheCredentialTurnsPushOff`,
`ANewAuthorityWithAKeptTokenTurnsPushOff`, `ExistingLinksDoNotAllowPush`, `TheDefaultBranchIsRefusedOnlyWithPushEnabled`, `HandoverIsRefusedWhileADeliveryIsInProgress`,
`HandoverIsRefusedWhileThePushedCommitIsNotSynced`, `AnotherBranchIsNotRefused`, `NothingIsRefusedWithPushDisabled` (the last four on the pure rules),
`ADeliveryRoundTripsThroughPostgres`, `TheDatabaseRefusesInconsistentDeliveries`, `OneDeliveryPerRun` (live PostgreSQL), `RepositoryLinkApiRoundTripsAllowAgentPush`,
`ApprovalOperationIsGone`, plus the parity and schema tests that exist.

Also run: redocly lint and bundle; the live PostgreSQL tests with `TASKPILOT_PG_TEST` on a throwaway container you start and remove (own name, no volume, own port); the init script twice
on an empty database, and once on a database with the previous schema (`git show 51fc462:db/init/010-schema.sql`) and a stored link, run and activity entry: rows unchanged.
