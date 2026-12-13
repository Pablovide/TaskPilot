# ADR 0103 - Repository link rules and sync state

- Status: Accepted
- Date: 2026-11-30
- Amended by: [0154](0154-postgresql-xmin-concurrency.md) (the link's own concurrency token),
  [0155](0155-postgresql-types-and-collations.md) (the branch name collation)

## Context
Task 3.5b gives a project one read-only repository that the Worker clones. The domain must restrict the address (G2), let an
update keep the stored credential (G3), record the state of the clone (G4) and hold the branch list, because the Api cannot read
the Worker-only clone volume (C7). This supersedes ADR 0036.

## Decision
- **Address.** `RepositoryUrl` accepts only an absolute `https` URL with a host. Another scheme, including scp-like
  `git@host:path`, is `Projects.RepositoryUrlSchemeNotAllowed`; user information, a query or a fragment is
  `Projects.RepositoryUrlInvalid`. The allow-list (trailing dots and IP literals included) belongs to `IRepositoryUrlPolicy`.
- **Credential.** `UpdateRepositoryLink` takes a `RepositoryCredentialUpdate`: `Keep`, `Clear` or `Replace(secret)`. In the API an
  omitted `credentials` keeps, `null` or empty clears. It returns whether URL, default branch or credential changed.
- **What an update resets.** A new URL: status `NeverSynced`, no `LastSyncedAt`, error, head, size or branches. A new default
  branch: only `HeadCommit`, which belonged to the old branch. A new credential: nothing.
- **State machine.** `MarkSyncQueued` and `MarkSyncStarted` apply to the current link in any state. `RecordSyncSucceeded` and
  `RecordSyncFailed` apply only to the current link while `Syncing`. Everything else returns `SyncTransition.Stale` and changes
  nothing; stale is not a failure. So a report for an unlinked or replaced link is dropped, and so is the report of a sync that was
  queued again while running (for example after an update).
- **Failure text.** Only the seven messages of `RepositorySyncFailures` are stored. A failure keeps the last success
  (`LastSyncedAt`, head, size, branches). The `now` argument of `RecordSyncFailed` is not stored.
- **Branch snapshot.** `RepositoryBranch(Name, HeadCommit, LastCommitAt)`, one per case-sensitive name, sorted newest first,
  at most 500, the default branch always kept. It is an owned collection in `projects.RepositoryBranches` with primary key
  `(RepositoryLinkId, Name)` and a binary collation on `Name`, cascading with the link.

## Options considered
- A `bool keepCredential` plus a nullable secret: rejected, it has a meaningless fourth combination.
- A new link id when the URL changes: rejected, C12 keeps the id; the status rule covers in-flight syncs.
- Guarding reports by link id only: rejected, the report of a superseded sync would overwrite the state of the newer request.
- A `Result` failure for stale reports: rejected, a stale message is acked, not handled as an error.
- A JSON column for the branches: rejected, C7 asks for a table with a unique `(link, name)`.
- A non-owned child collection: rejected, every repository load would need an explicit include and a missed one would make the
  next sync insert duplicate keys.
- Case-insensitive branch names (the database default collation): rejected, `fix` and `Fix` are two git branches.

## Consequences
- Whoever changes a link calls `MarkSyncQueued` when `UpdateRepositoryLink` returns true.
- The Worker must reload the project after the long clone call and before `RecordSync*`; the status rule only protects a report
  made against current data. `RepositoryLinks` has no concurrency token of its own and a change to it does not bump the project's
  `rowversion`, so a write in the moment between that reload and the save is not detected.
- A queued message that is lost (publish failure after the commit) leaves the link `Queued`; the application layer decides how to
  recover (ADR 0104).
- Every load of a project brings up to 500 branch rows with it.
- The migration adds `SyncStatus` (0 for existing rows), three nullable columns and the branch table.

## Amendment (3.5b review 1)

- **Credential and authority (R1-03, narrows G3).** `Keep` becomes `Clear` when the new URL has another authority: IDN host
  (any case) or effective port. A change of path keeps the token. Whoever may edit a link cannot read its token, so must not be
  able to choose which server receives it. Rejected: answering 400 until `credentials` is sent, which makes every client
  handle one more error to reach the same state.
- **Sync state start (R1-02).** `SyncStateChangedAt` is set by every `MarkSyncQueued` and `MarkSyncStarted` (so each attempt
  restarts it) and is null in every other state. A `Queued` or `Syncing` link is stale when it is older than
  `Git:SyncTimeoutSeconds` plus 120 s (`RepositorySyncTiming`), or has no start time (a row from before the column). A stale
  link may be queued again. This is how a lost message or a dead worker recovers, without a sweep. `MarkSyncStarted` still
  applies in every state, so a new message takes over a stale `Syncing` link; a fresh one is not protected from it, because a
  redelivery after a crash must resume at once. Rejected: a startup and periodic sweep (another moving part that needs the
  broker and the database), and separate requested and started columns (one start time answers the question).
- A long queue can make a healthy `Queued` link stale. Requesting it again then publishes a second message, which only syncs the
  repository once more.
- **Concurrency (R1-05).** `RepositoryLinks` has a `rowversion` of its own (migration `RepositorySyncConcurrency`). This
  replaces the consequence above that a write between the Worker's reload and its save is not detected. Rejected: a conditional
  update of the status alone, which would not protect the URL, the credential or the Worker's report.

## Amendment (PostgreSQL migration, ADR 0157)

- **Concurrency.** The database is PostgreSQL (ADR 0157). `RepositoryLinks`' own concurrency token (the "rowversion of its
  own" above) is now the `xmin` system column, the same mechanism as every aggregate root — see ADR 0154. The rule is
  unchanged: a change to the link does not bump the project's version, and a write between the Worker's reload and its save
  is still detected by the link's own token, not the project's.
- **Branch name collation.** The "binary collation on `Name`" above (SQL Server's `Latin1_General_100_BIN2`) is PostgreSQL's
  deterministic `"C"` collation — see ADR 0155. Both are byte-order, case-sensitive comparisons; the rule that `fix` and `Fix`
  are two distinct git branches is unchanged.
