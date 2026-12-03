# WS2 report - Worker: sync handler, clone store, address filter

Agent: Claude Code. Branch `Pablovide/feat-git-repositories-ws2`, from `feat/git-repositories` at b4d621c. Not pushed.

## Summary

The Worker side of repository sync is built: `RepositorySyncHandler`, the LibGit2Sharp clone store and locator, the address
filter with a pinned https transport (so no DNS-rebinding residual risk), the startup self-check and `RepositorySyncConsumer`.

**Until WS1 is merged, the Worker cannot sync:** `IRepositoryUrlPolicy` has no implementation on this base, so the handler cannot
be resolved. It must be registered in `AddInfrastructure`, which the Worker calls.

## Files

| Area | Files |
|---|---|
| Domain.Impl | new `Projects/Repositories/Sync/{RepositorySyncHandler, RepositorySyncHandling}`; `DomainServiceCollectionExtensions` (handler registration) |
| Infrastructure `Git/` | new `RepositoryCloneStore` (store and locator), `CloneDirectory`, `HostAddressFilter`, `IHostAddressResolver`, `PinnedConnector`, `PinnedHttpsSubtransport`, `GitFetchSession`, `GitRuntime` (with `GitSelfCheck`), `RepositoryCloneServiceCollectionExtensions` |
| Infrastructure, other | `InfrastructureServiceCollectionExtensions`: one line, `.AddRepositoryCloneStore()`. `Messaging/RabbitMqConnection` (lead grant): new `CreateConsumerChannelAsync`; the shared channel and the agent run consumer are unchanged |
| Worker | new `RepositorySyncConsumer`; `Program.cs`: ONE line, `builder.Services.AddHostedService<RepositorySyncConsumer>();` |
| Tests | `Domain.Tests/Projects/Repositories/Sync/RepositorySyncHandlerTests`; `Api.Tests/Infrastructure/Git/{CloneStoreHarness, RepositoryCloneStoreTests, HttpsTransportTests, HostAddressFilterTests, LiveGitTests}` |
| Docs | ADR 0107, ADR 0108, this report |

## Decisions implemented (G/C ids)

G2 (network check, pinning, redirects), G3 (credential only through the callback), G4 (consumer, handler, fixed reasons), G5
(clone store, depth 1, size, timeout, lock, delete), G10 (self-check line only), G12 (WS2's tests, live test). C3 (verified), C5,
C7 (snapshot, cap 500), C8 (locator), C9, C11, C12.

**C3 result:** `Repository.Clone` with `IsBare` and `Depth = 1` is shallow against github.com (history of 1 on every branch).
`Init` plus `Commands.Fetch` with a depth downloads the whole history, as the lead found.

## Tests added

- Handler (23 cases): call order (`MarkSyncStarted`, save, policy, store, discard, reload, record, save), each fixed reason,
  refused host, stale and superseded reports, unlink while syncing, delete (including the current link), abandon, exceptions.
- Clone store: bare clone, refspec, no working tree, hooks or tags, token absent from every file, never decrypted for a path
  remote, re-sync and pruned branch, cap 500, missing default branch, failed sync keeps the last clone, size limit (new and
  grown), URL change, sibling cleanup, delete with read-only files, cancellation, unusable root, DI, self-check logs once.
- Https transport through libgit2, no network: status mapping, challenge answered with the token in the header only,
  undecryptable token, user name per host, cross-origin redirects refused, same-host redirect followed, redirect loop, size cut
  off during download, timeout, caller cancellation, per-link lock, real handler refusing inward addresses, DNS failure.
- Address filter: both ends of the blocked IPv4 ranges (also IPv4-mapped), blocked IPv6 ranges, public addresses allowed.
- Live (`TASKPILOT_LIVE_GIT=1`): https://github.com/octocat/Hello-World cloned twice (shallow, real resolver), and a
  repository that does not exist.

## Verification

| Command or check | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1660 passed; Api.Tests 550 passed, 12 live skipped; 0 failed |
| `TASKPILOT_LIVE_GIT=1`, filter `Category=LiveGit` | 2 passed. Head `7fd1a60b01f91b314f59955a4e4d4e80d8edf11d`, branches `master`, `octocat-patch-1`, `test`; the missing repository gave "Authentication failed" (GitHub challenges) |
| Git tests in `mcr.microsoft.com/dotnet/sdk:10.0` (Linux, scratch copy of the source, live on) | 140 passed, 0 skipped. Run before the last two small edits (ack placement, `GitRuntime.Initialize` in the locator) |
| Api started in Development (`--no-launch-profile`, unreachable database) | "Application started" with the new registrations |
| End to end through `RepositorySyncConsumer`, throwaway host not committed: own temporary RabbitMQ container, scratch LocalDB database (both removed), real EF, handler, store and github.com; fake URL policy | passed on the final code: sync and re-sync `Succeeded` with 3 branches; delete removed the clone; a sync for the unlinked link was stale; an unknown type was dead-lettered; with the database dropped, 3 attempts then dead-letter (`queue=0 dlq=2`) |
| `web/`: `npm ci`, `npm run lint`, `npm run typecheck`, `npm run build` | passed; no web file touched, so the colour / arbitrary-value grep has nothing to check |
| Playwright, with and without profile `ai` | NOT RUN: a `taskpilot` compose stack that WS2 did not start holds the stack's ports and was left untouched; this base also lacks WS1's URL policy |
| Worker container image | NOT RUN (WS4 owns the Dockerfile and compose) |
| Real private repository with a real token | NOT RUN: tests use no real tokens |

One end-to-end run first failed with "Network error": its clone root was inside a very deep scratch folder, past the Windows 260
character path limit. With a short root it passed (ADR 0107, consequences).

## DECISION items

| What | Why | Rejected |
|---|---|---|
| Every sync is a fresh depth-1 clone into `<linkId>.new`, then swapped in | the only shallow path found; tests run the same path | fetch into the existing clone (shallow re-fetch not testable offline); full fetch |
| A failed sync keeps the last clone; "too large" and a changed address delete it | clone stays consistent with the snapshot; G5, C12 | deleting on any failure |
| Download also cut off when received bytes pass the limit | the disk cannot be filled before the measurement | measuring only afterwards |
| Own `https` `SmartSubtransport`, fetch only | pinning, redirect control, exact statuses | libgit2's transport plus a recorded rebinding risk |
| Same-host https redirects followed for the first request only; others "Host not allowed" | renamed repositories, URLs without `.git` | refusing all |
| Extra blocked ranges; IPv6 limited to 2000::/3 with exceptions | fail closed (ADR 0108) | deny list only |
| No proxy | a proxy would resolve the host itself | honouring proxy variables |
| Machine git configuration not read | `insteadOf`, headers, hooks, TLS settings | default search paths |
| User name per host (ADR 0108) | each host's documented value | one name for all |
| A delete naming the current link is ignored | it would remove the clone in use | obeying every message |
| 3 in-process attempts (5 s, 10 s), then `AbandonAsync` and dead-letter | classic queues keep no attempt count | requeue |
| Abandoned sync records "Network error" | G4 allows only the fixed texts | leaving the link `Syncing` |
| `now` is a `Func<DateTimeOffset>` parameter | Domain never reads the clock (B12); the time is the end of the sync | `TimeProvider` (fails the convention test) |
| Handler registered through a factory method, by `Type` | the Api would fail start-up validation until the ports exist; a typed lambda fails the module convention | `AddScoped<RepositorySyncHandler>()` |
| Both hosts register the clone store, only the Worker resolves it | WS3 needs the locator; no side effect until resolved | a second Worker-only call in `Program.cs` |

## Requests for changes outside owned files

1. **WS1 / lead:** register `IRepositoryUrlPolicy` inside `AddInfrastructure`, then check that the Worker resolves
   `RepositorySyncHandler` (its build-time validation is off, so a missing port shows only at the first message, which is then
   retried and dead-lettered).
2. **Lead:** index ADR 0107 and 0108 in `docs/adr/README.md`.
3. **WS3:** the locator answers false when there is no clone, also for a link with `HasSuccessfulSync` ("too large" deletes it,
   a wiped volume too, and the instant of a swap). Handle it, for example as `Projects.RepositoryNotSynced`. Open the
   repository per request and dispose it quickly (on Windows an open handle makes the swap fail and retry). The clone is
   shallow: do not walk history. Read `refs/remotes/origin/<branch>`, not `HEAD`. Do not call
   `GlobalSettings.RegisterSmartSubtransport` or change the config search paths.
4. **WS4:** the self-check line to look for is `Git library loaded: LibGit2Sharp ...` (a load failure logs `The native Git
   library could not be loaded`). The Worker needs the same `Secrets__*` values as the Api (compose already passes them). In
   `running-locally.md`: no HTTP proxy support, one Worker per volume, keep `Git__SyncTimeoutSeconds` well under RabbitMQ's
   30 minute consumer timeout, and on Windows keep `Git__ClonesRoot` short. `messaging.md` can take the consumer's retry policy
   from ADR 0107.
5. **WS6:** a repository that does not exist on github.com ends as "Authentication failed", not "Repository not found". A wrong
   token on a public repository succeeds, because the token is only sent when the host asks.
