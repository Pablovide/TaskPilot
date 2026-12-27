# ADR 0107 - Repository clone store and sync worker

- Status: Accepted (amended by [0160](0160-every-move-to-done-queues-a-repository-sync.md): the replaced clone is kept as `<linkId>.old`;
  and by [0166](0166-push-safety-and-test-hosts.md): a push holds the link's lock and borrows the clone from `<linkId>.push`; the clone itself is still only read)
- Date: 2026-11-30

## Context
The Worker keeps a read-only clone of each linked repository (G4, G5, C5, C7, C9, C12) and consumes the `repository-sync` queue
(ADR 0104). C3 left open whether LibGit2Sharp 0.32.0 can fetch shallow.

## Decision
- **Layout.** A bare repository in `<Git:ClonesRoot>/<projectId>/<linkId>`; both segments are formatted ids. Refspec
  `+refs/heads/*:refs/remotes/origin/*`. No checkout, no submodule recursion, no tags (any that arrive are removed), the `hooks`
  folder libgit2 creates is deleted. The system, global, XDG and ProgramData git configuration are not read, so nothing on the
  machine can rewrite the remote, add headers, set `core.hooksPath` or change TLS verification.
- **Shallow.** Verified on 0.32.0 against github.com: `Repository.Clone` with `IsBare` and `FetchOptions.Depth = 1` makes a
  shallow clone (history of 1 on every branch). `Repository.Init` plus `Commands.Fetch` with a depth downloads the whole history.
- **Every sync clones again.** It clones into `<linkId>.new` and swaps that in when it succeeds. The clone it replaces stays as `<linkId>.old` if a branch moved (ADR 0160). Depth is 1 for https and 0 for
  the file path remotes of the tests (the local transport has no shallow support).
- **What a failure leaves.** The clone of the last success stays, so it keeps matching the stored branch snapshot. Two cases
  delete it: the address differs from the new one (C12, removed before the fetch) and "Repository too large".
- **Size.** The files of the new clone are summed after the fetch. The download is also cut off when the bytes received alone pass
  `Git:MaxRepositorySizeMB`.
- **Timeout.** The blocking libgit2 call runs on a thread of its own. One token, cancelled after `Git:SyncTimeoutSeconds`, cancels
  the https requests and makes the progress callbacks return false. Nothing is abandoned in the background.
- **Concurrency and cleanup.** One `SemaphoreSlim` per link id covers sync and delete. After a success the other link folders of
  the project are deleted, except a locked one (C12). One delete helper clears read-only attributes and never follows a link (C5).
- **Errors.** Business failures become the fixed reasons. A disk, lock or library problem throws. Logs carry the exception type,
  the project id and the link id; never exception text.
- **Handler.** `RepositorySyncHandler` (Domain.Impl): `MarkSyncStarted`, save, URL policy, store, discard, reload, record, save.
  A delete that names the project's current link is ignored. `now` is passed as a function, because a sync ends long after its
  message arrives.
- **Consumer.** `RepositorySyncConsumer` has its own channel (`RabbitMqConnection.CreateConsumerChannelAsync`), prefetch 1 and
  manual ack. An unreadable or unknown message is rejected to the dead-letter queue. An exception is retried in process, in a new
  scope, 3 attempts (5 s, then 10 s apart); then `AbandonAsync` records "Network error" if it can and the message is
  dead-lettered. At shutdown the message stays unacknowledged.

## Options considered
- Fetching into the existing clone: rejected. A shallow re-fetch cannot be covered without a live server, old history piles up
  after force pushes, and a crash can leave lock files. The offline tests would exercise another path than production.
- Full clone and incremental fetch: rejected, it downloads the whole history and counts it against the size limit.
- Requeue instead of in-process retry: rejected, a classic queue keeps no attempt count, so a poison message would loop.
- Sharing the agent run channel: rejected, deliveries of a channel are handled one at a time.

## Consequences
- Each sync downloads the tips of all branches again, and needs disk for three clones while it runs and for two at rest (ADR 0160).
- A reader sees one complete clone or, during the swap, none. On Windows the swap fails while a reader holds the folder open; the
  consumer's retry covers it.
- After "Repository too large" the link may still report an earlier success while no clone exists; the locator answers false.
- One Worker instance per clone volume. Locks are in process, so two instances are not supported.
- RabbitMQ closes a channel whose delivery stays unacknowledged longer than its consumer timeout (30 minutes by default), and this
  consumer does not reopen a channel the broker closed that way. Keep `Git:SyncTimeoutSeconds` well under it.
- On Windows (development) a long `Git:ClonesRoot` passes the 260 character path limit inside the clone; libgit2 then fails and
  the sync reports "Network error". The default root is short enough. Linux is not affected.
- libgit2 does not say whether an error was local or remote, so another local write error inside the clone call can also be
  reported as "Network error".

## Amendment (3.5b review 1)

- **Commit dates (R1-01).** A committer date that .NET cannot represent becomes the Unix epoch for that branch, which then sorts
  as the oldest. A branch whose tip cannot be read is left out. One branch never fails the sync; without a readable default
  branch it reports "Default branch not found". libgit2 itself replaces a time zone offset it finds invalid. Rejected: leaving
  out every branch with an odd date, which would fail the sync when it is the default branch.
- **Handler (R1-05).** Every save of the handler checks the link's `rowversion`. A lost save is applied once more to reloaded
  data, where the state rules judge it again; if it no longer applies or loses again, the message is stale and is acknowledged.
  A link left pending that way recovers through the stale rule (ADR 0103).
- **Consumer (R1-12).** When its channel shuts down or the broker cancels the consumer, it closes the channel and subscribes
  again on a new one. Rejected: stopping the process so that the host restarts it, which also stops the agent run consumer. This
  replaces the consequence above that the consumer does not reopen such a channel.
- **Timeout cap (R1-12).** `Git:SyncTimeoutSeconds` is at most 1500, below the broker's default consumer timeout of 30 minutes.
  The three in-process attempts of one delivery share that broker timeout: three attempts that each run close to a long timeout
  can still pass it. The channel is then closed, the consumer subscribes again and the message is delivered again.
- **Declarations (R1-11).** `RabbitMqConnection` declares the topology on a local channel and publishes it to its field only
  after every declaration succeeded; on failure it disposes the channel.
- **One delivery at a time (review 2, R2-01).** Each new channel has its own dispatcher, so after a resubscribe a redelivery could
  run beside the handler of the lost channel. The consumer holds one per-process gate for the whole handling of a delivery and skips
  a delivery whose channel closed while it waited (the broker delivers it again).
