# Review 2: task 3.5b Git repository access, review 1 fixes

**Summary: 2 findings: 0 high, 0 med, 2 low.** R1-01 to R1-13 are fixed as the brief and the recorded DECISIONs say. Some have
no automated test or no live probe (verdict table). No regression was found in the stale rule, the `rowversion` write paths,
the port rule or the authority comparison. R2-01 is a narrow side effect of the R1-12 fix.

Scope: `d1fd8dd..76453fb`. Stack: compose project `taskpilot` of the lead's checkout (its HEAD `84bdf5a` adds only
orchestration docs to `76453fb`), without profile `ai`, default allow-list. No product file was changed and the stack was only
read. Probe scripts are outside the repository.

## Findings

### R2-01 (low): after a resubscribe, a redelivery runs beside the handler of the lost channel

- **Evidence.** Real `RepositorySyncConsumer` and `RabbitMqConnection` from `76453fb`, a separate disposable RabbitMQ 4.4.0, and
  a fake clone store with a 25 s `DeleteAsync`. All connections were closed during the delivery. The consumer subscribed again,
  and 11.6 s after the first handler started the redelivery started next to it (`running=2`, `maxConcurrent=2`). Both ended
  with `Handled DeleteRepositoryClone: Deleted`. The queue ended with 0 messages and 1 consumer. Each new channel has its own
  dispatcher, so nothing in `src/TaskPilot.Worker/RepositorySyncConsumer.cs:52-77` waits for the old handler. By code reading,
  the old code kept one channel and consumer, so its dispatcher would have delivered one message after the other.
- **What still holds.** `RepositoryCloneStore` is a singleton and its per-link gate serialises the two clone operations, so one
  link is never cloned twice at once. The `rowversion` stops a blind overwrite. Prefetch 1 and one requeued head message mean
  the overlap seen is of the same message.
- **Impact for `SyncRepository`** (code reading, not run with real clones). The redelivery marks `Syncing` and waits for the
  gate. The first handler then reloads and records its result. The redelivery clones again and its report is `Stale`.
  So the clone on disk can be newer than the stored head and branch snapshot until the next sync, and a different outcome of the
  second run is dropped. Rarely, a second run that ends "Repository too large" deletes the clone of a link shown as
  `Succeeded`. If the first run ends in `AbandonAsync`, the link says `Failed` although the second run may succeed. The gate
  wait also counts against the stale limit (timeout + 120 s), which covers one attempt only.
- **Fix.** Keep one delivery in progress per process: a `SemaphoreSlim(1, 1)` owned by the consumer, held for the whole of
  `HandleDeliveryAsync`. After acquiring it, return if the delivery's channel is closed (the broker delivers again). Or await
  the running handler before subscribing again. Note the behaviour in ADR 0107.

### R2-02 (low): some docs still describe the behaviour from before the fixes

- `docs/api/conventions.md:234-235`: "omitting `credentials` keeps the stored token", with no host or port exception, and "empty
  string" instead of blank. A client that follows this loses its token on a host change (seen live). This contradicts
  `projects.yaml` and ADR 0103.
- `docs/api/flows/repository-link.md`: the diagrams still say `credentials omitted = keep, null or empty = clear` and
  `else already Queued or Syncing` -> 202 with the current state, with no stale branch. The paragraph added at the end says
  otherwise.
- `docs/architecture/messaging.md:36-38`: still points to ADR 0104 for a "recovery requirement" of a lost publish. It does not
  say that the stale rule (ADR 0103 amendment) now meets it.
- **Fix.** Add the host or port exception and "blank" to `conventions.md`; correct the two diagram lines; in `messaging.md` name
  the stale rule.

The other listed docs match the code: `projects.yaml` (the bundle has `syncStale`), `git.md`, the amendments of ADR 0103,
0106 to 0111 (0107 does not mention R2-01), `running-locally.md`, `schema.md`, `domain-model.md`. `010-schema.sql` adds both
columns.

## Verdicts for R1-01 to R1-13

| Id | Verdict | Automated test | Live |
|---|---|---|---|
| R1-01 | Fixed | Yes. The skip of an unreadable tip has none | `gitlab-test`, with and without `.git`: `Succeeded`, 133 branches, `spooky-stuff` dated `1970-01-01`; second sync `Succeeded`. The context provider reads no commit signature (code search) |
| R1-02 | Fixed (`syncStale` DECISION) | Yes (disconnect, hanging publish, stale and fresh states) | Abort loops: 28 aborted of 260 `PUT`, no stuck link. A forced stale response enables "Sync now", shows the note and keeps polling. A real stale link and a hanging broker: NOT RUN (needs a database write or a broker stop) |
| R1-03 | Fixed (narrows G3, recorded) | Yes, domain and HTTP | Other host: `hasCredentials: false`. Path, branch, upper case and `:443` keep it; a new token with a new host is stored. Form hint shown for another host or port only |
| R1-04 | Fixed | Yes, HTTP | `123`, `true`, `false`, `0`, objects, arrays: 400 on `credentials`, token kept (`PUT`); 400 on `POST`. Blank, empty, null: no token |
| R1-05 | Fixed | Yes, with fake units of work; opt-in SQL test passed here on LocalDB (SQL Server 2019) | 4 rounds of 6 parallel Syncs: all 202, 1 publish and 1 handled each. Parallel link and `PUT`: 1 publish each, losers 409. No API error in that run |
| R1-06 | Fixed | Yes | After the limit: upper, mixed, `N`, `B`, `P`, `%2D`, padded, trailing slash, other path case: all 429 |
| R1-07 | Fixed (docs) | Not applicable | Read against the code |
| R1-08 | Fixed | Yes | NOT RUN: no HTTP operation returns the context |
| R1-09 | Fixed | Yes | `:22`, `:80`, `:8080`, `:0`, `PUT :8443`, trailing dot: 400 `RepositoryHostNotAllowed`; `:443`: 201, `Succeeded`. A `host:port` entry: tests only (default allow-list) |
| R1-10 | Fixed | Test suites below | 409 `Concurrency.Conflict` and `RepositoryAlreadyLinked` seen as documented; error table and topology read. Redocly lint: NOT RUN |
| R1-11 | Fixed (code reading) | **None** | The race: NOT RUN. The probe broker got its topology from this code and publishes after a reconnect were routed |
| R1-12 | Fixed; side effect R2-01 | Cap only. **None** for the consumer | Resubscribe run on the separate broker (below). The consumer timeout itself: NOT RUN (did not fire) |
| R1-13 | Fixed | None (no web unit runner) | "Sync now" has the same computed colours and border as Edit and Unlink (white, `rgb(212,212,216)` border) |

## Regression checks

| Question | Result |
|---|---|
| Can a healthy running sync be re-queued? | Not in the normal flow: each attempt restarts the time, and the clone is cut off at the timeout, 120 s before the stale limit. A healthy `Queued` link behind a long queue can be (recorded in ADR 0103). With one consumer and prefetch 1, the second message runs after the first. The exception is R2-01 |
| Per-link gate | Still effective: one singleton store per Worker. A re-queued running sync would also report `Stale`, because `RecordSync*` needs `Syncing` |
| `rowversion` write paths | Link, Update, Sync, Unlink and the failure record use `SaveCheckedAsync`; so does the Worker, with one reload. Other project writes load the link without changing it. Live: 12 `PUT` / `DELETE` calls 0-990 ms after a link all succeeded and settled. 5 unlinks in parallel with Sync: 1 got 204, 4 got a documented 409 with the link left in place and then `Succeeded`. No Worker warning, dead letter or API `fail` in that run. Whether the Worker's reload-and-retry ran live is not visible in the logs |
| Cascade to `RepositoryBranches` | Unlinks of synced links: 204 (also in the race run); `DeleteRepositoryClone: Deleted` in the Worker log. A refused unlink left the link |
| Publish off the request token | Commit, publish and failure record each have a 10 s token, passed to the channel setup and the publish, so about 30 s at worst (code reading). If a save exceeds its limit, the request fails and the stale rule recovers the link |
| API errors in the abort loop | The second loop logged 4 `fail:` entries. The ones read are request-token cancellation during the first load (`SplitQueryingEnumerable`, "Operation cancelled by user") and while writing the error response. Reads use the request token, so nothing is stored |
| Resubscribe loop | Single consumer after 3 forced connection closes (so the closed channel is not recovered a second time). Broker app stopped 40 s: 7 log lines, delays 1, 2, 4, 8, 16, 30 s; 1 consumer after restart. Deleted queue: same backoff, 7 lines in 60 s, no tight loop. It does not redeclare the queue while the publisher channel is open, so it needs a restart or a new publisher channel (the old code also stopped consuming; not a finding) |
| `host:443` | A bare entry and `host:443` both match a URL on the effective port 443; another port needs its exact entry |
| IDN authority | Both sides use `IdnHost`, ignoring case, plus the effective port. The web hint uses `URL.host`, which agreed in the cases tried. A difference in spelling can only drop the token, not send it elsewhere |

## Probe log

API on `http://localhost:8080/api/v1` as the administrator. Probe projects are named `Review2 ...`. The only tokens used were
fake ones; the `PUT` bodies of the R1-03 and R1-04 probes did not repeat the token.

- URL, credential, port, rate limit, race and abort probes: results in the tables above. First abort loop: 5 aborted, 105
  completed, 104 published, 104 handled. Second: 23 aborted, 127 completed, 120 published, 120 handled.
- Queues after the API probes: `repository-sync`, `repository-sync.dlq`, `agent-runs`, `agent-runs.dlq` all 0 messages.
- UI: Playwright, Chromium 1440x900. No removal hint for `.git`, `:443` or another host case; hint for `:8443` and gitlab.com.
  Stale response: `aria-disabled=false`, `aria-describedby=repository-stale-note`, 3 reads in 9.5 s.
- Broker probe: an extra container `review2-rabbit` (image `rabbitmq:4-management`, `127.0.0.1:5699`), not part of the compose
  project, removed afterwards. The consumer was built from a `git archive` copy of `src` in the scratchpad, with fake handler
  ports and `DeleteRepositoryClone` messages. Setting `consumer_timeout` to 10 s at run time and reconnecting did not close the
  channel during a 100 s delivery, so the broker-timeout path is NOT RUN. A channel shutdown caused by a closed connection was
  run.
- `dotnet test TaskPilot.Api.Tests -c Release` filtered to `Infrastructure.Git`, `Repository`, `GitOptions`: 330 passed, 4
  skipped (opt-in), 0 failed.
- `dotnet test TaskPilot.Domain.Tests -c Release` filtered to `Repository`: 188 passed.
- `Category=LiveSql` with `TASKPILOT_SQL_TEST` on LocalDB: 1 passed.
- NOT RUN: full solution test, build with `--no-incremental`, format, web lint / typecheck / build, Playwright E2E suite,
  `LiveGit` tests (outside this review's checks).
