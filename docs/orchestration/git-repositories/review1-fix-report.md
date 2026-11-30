# Review 1 fixes: report (task 3.5b)

All findings assigned to this task are fixed: R1-01 to R1-06, R1-08, R1-09, R1-11 to R1-13 and the `projects.yaml` part of
R1-10. R1-07 and the rest of R1-10 belong to the lead; `git.md`, ADR 0110, `messaging.md`, `conventions.md` and the status file
were not edited. The running compose stack was not touched.

## Per finding

Paths are relative to `src/` unless they start with `docs/` or `web/`.

### R1-01 (fixed): out-of-range commit date

- **How.** `RepositoryCloneStore.ReadTip` / `CommitTime`: a committer date .NET refuses (`ArgumentException`) becomes
  `DateTimeOffset.UnixEpoch`; a tip libgit2 cannot read (`LibGit2SharpException`) drops that branch only.
- **Tests.** `RepositoryCloneStoreCommitDateTests` writes raw commit objects through the object database: two dates out of range
  (one is gitlab-test's), the same on the default branch, and two out-of-range offsets. libgit2 replaces an invalid offset
  itself, so for offsets the test asserts that the sync succeeds with the timestamp unchanged, not the epoch.
- **Not covered.** No test makes a tip unreadable (the skip path).

### R1-02 (fixed): link stuck in `Queued` / `Syncing`

- **How.** Publish, failure record and the unlink's delete message run on their own 10 s tokens. `SyncStateChangedAt` is set by
  `MarkSyncQueued(linkId, now)` / `MarkSyncStarted(linkId, now)` and cleared otherwise. `SyncAsync` queues again when the
  pending state is older than `Git:SyncTimeoutSeconds` + 120 s (`RepositorySyncTiming`, from the same `Git` options).
- **DECISION.** The commit that a message follows (Link, Update, Sync, Unlink) is also off the request token, with the same
  10 s limit: a cancellation that arrives while the database commits would leave the state stored and unpublished.
- **DECISION.** A pending row without a start time (written before the migration) is stale.
- **DECISION.** `RepositoryLink` gains the response field `syncStale` (required boolean, computed by the server), because the UI
  must enable "Sync now" and does not know the timeout. Contract, DTO, TS type and the E2E key list follow. The page shows a
  short note under the actions while it is true.
- **DECISION.** The Worker's guard needed no change: `MarkSyncStarted` already applies in every state, so a new message takes
  over a stale `Syncing`. A fresh one is deliberately not protected, or a redelivery after a crash would be dropped.
- **Tests.** `ProjectRepositoryServiceTests`: disconnect during commit and publish, a cancelled publish, a hanging publish, stale
  and fresh `Queued` / `Syncing`. `ProjectRepositoryReviewRulesTests`: start time and limit. `RepositorySyncHandlerTests`:
  takeover of a stale `Syncing`.

### R1-03 (fixed): kept token follows the new host

- **How / DECISION (narrows G3).** `RepositoryLink.Update`: `Keep` becomes `Clear` when `RepositoryUrl.HasSameAuthority` (IDN
  host, any case, and effective port) is false. `projects.yaml`, ADR 0103 and the form hint say so.
- **Tests.** Domain theory (path, case, explicit 443, other host, other port, leaving a port, replacement) and HTTP theory.

### R1-04 (fixed): non-string `credentials`

- **How.** `RepositoryCredentialAttribute` (renamed from `...LengthAttribute`) accepts absent, `null` or a string up to 1024.
  A whitespace-only string is "no token" on Link and "clear" on Update.
- **Tests.** HTTP: `123`, `true`, object and array on POST and PUT give 400 on `credentials` and the token stays; blank value on
  both operations.

### R1-05 (fixed): concurrent requests

- **How.** `RepositoryLinks.Version rowversion` (migration `20261130185746_RepositorySyncConcurrency`, which also adds
  `SyncStateChangedAt`; `db/init/010-schema.sql` regenerated). A Sync that loses its save reloads and answers 202 without
  publishing; Link, Update and Unlink answer 409 `Concurrency.Conflict`. `RepositorySyncHandler` applies a lost save once more
  on reloaded data and otherwise reports stale (ack).
- **DECISION.** When the save that records a failed publish loses, the response is the stored state, not the unsaved one.
- **DECISION.** `AbandonAsync` follows the same one-retry rule.
- **Proved.** Against SQL Server LocalDB (2019), opt-in `RepositoryLinkConcurrencySqlTests` (`TASKPILOT_SQL_TEST`): the new
  columns are added over an existing link row (migrate down and up); of two `DbContext`s queuing the same link the second save
  fails with `PreconditionFailed`; the winner can save again (row version refreshed); a delete over a changed row is refused.
  The idempotent script also applied twice to an empty LocalDB database. Both databases were dropped. SQL Server 2019 is not the
  compose version.
- **Unit level only.** Service and handler reactions to a lost save use fake units of work. The review's parallel HTTP probes
  were not repeated against a running stack.

### R1-06 (fixed): limiter key

- **How.** The key uses `Guid.TryParse(...).ToString("D")`; other values share the bucket `unknown`.
- **Tests.** HTTP: after the limit, the upper case, `N` and `B` spellings are 429. The route constraint means an unparsable
  value does not normally reach the policy, so that branch has no test.

### R1-08 (fixed): credential files

- **How.** The names and folders of the brief added to `RepositoryExclusions` (`.netrc` and `.git-credentials` were there).
  `secrets.*` replaces the three `secrets.json|yml|yaml` entries and also leaves out a source file such as `Secrets.cs`.
- **Tests.** `RepositoryContextRulesTests`: excluded and kept cases.

### R1-09 (fixed): ports

- **How.** `RepositoryUrlPolicy`: a bare entry allows port 443 only; another port needs `host:port` (`[ipv6]:port`).
  `GitOptions` validation accepts such entries (before, a port stopped startup). `projects.yaml`, ADR 0108, `.env.example`.
- **DECISION.** An entry `host:443` also allows the URL without a port (same effective port).
- **Consequence.** The Worker applies the same rule, so an existing link on an unlisted port now fails "Host not allowed".
- **Tests.** `RepositoryUrlPolicyTests`, `GitOptionsTests`.

### R1-10 (my part, fixed)

`projects.yaml` declares 409 on Update and Unlink and both codes on Link (`RepositoryLinkConflict` replaces
`RepositoryAlreadyLinked`, `RepositoryConcurrencyConflict` is new); the controller attributes follow. Bundle and JSON fixture
regenerated.

### R1-11 (fixed, no test)

`RabbitMqConnection` declares on a local channel, disposes it on failure and sets the field only after all declarations. The
declarations and their order are unchanged. There is no broker test; the race was never reproduced.

### R1-12 (fixed, consumer part not run)

- **How.** `MaxSyncTimeoutSeconds` is 1500. `.env.example` and `running-locally.md` explain it.
- **DECISION.** The consumer subscribes again (new channel) on channel shutdown or broker cancel; it does not exit, which would
  also stop the agent run consumer. Closing the old channel removes it from the client's automatic recovery, so there should be
  no second consumer: this comes from the client library's design and was **not verified at run time**.
- **Limit.** The broker timeout covers all in-process attempts of one delivery, so repeated long attempts that end in
  exceptions can still pass 30 minutes. The consumer then subscribes again and the message is redelivered (ADR 0107).
- **Tests.** The cap (`GitOptionsTests`). The Worker has no test project, so the resubscription has none.

### R1-13 (fixed)

"Sync now" is `variant="secondary"`.

## Verification

| Check | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release --no-incremental` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain 1693 passed; Api 739 passed, 14 skipped (opt-in), 0 failed |
| `dotnet test ... --filter Category=LiveSql` with `TASKPILOT_SQL_TEST` (LocalDB) | 1 passed |
| `db/init/010-schema.sql` applied twice with `sqlcmd` (LocalDB) | both OK; `Version`, `SyncStateChangedAt` present |
| `npm run lint`, `npm run typecheck`, `npm run build` (after `npm ci`) | pass |
| Raw colour / arbitrary value grep in the touched web files | 0 |
| Redocly lint (root and `projects.yaml`), bundle, JSON fixture | valid, 0 errors 0 warnings; regenerated |
| Playwright E2E, compose stack, image build, RabbitMQ behaviour, `LiveGit` | NOT RUN (the lead rebuilds the stack and reruns E2E) |

## Requests for the lead

1. Rebuild `api`, `worker` and `web` and run `db-init` (new migration) before the E2E rerun. `api-repository.spec.ts` now
   expects the `syncStale` key. `project-settings.spec.ts` needed no change.
2. Update docs outside my ownership: `docs/db/schema.md` (two columns of `RepositoryLinks`); `docs/domain/domain-model.md`
   (`SyncStateChangedAt`, `IsSyncStale`, the `now` parameter of `MarkSyncQueued` / `MarkSyncStarted`, the narrowed Keep rule);
   `docs/domain/rule-coverage.md` if the new tests should be listed; `docs/api/flows/repository-link.md` (stale re-queue,
   token removal on a host change, 409s); ADR 0111 (secondary "Sync now", `syncStale`, the new form hint).
3. R1-07 / R1-10 files you own: `git.md` / ADR 0110 should mention the 1500 s cap, resubscription and the port rule;
   `conventions.md` should list `Concurrency.Conflict` for the repository operations if it lists codes per operation.
4. `running-locally.md`: I edited only the R1-12 paragraph. Its allow-list paragraph does not yet mention `host:port`
   (`.env.example` does).
5. An installation with `Git__SyncTimeoutSeconds` above 1500 now fails at startup.
