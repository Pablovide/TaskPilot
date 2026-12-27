# Git repository access

Task 3.5b lets a project link one HTTPS Git repository. The API stores the link and publishes work; only the Worker accesses
Git. Agents in tasks 3.6/3.7 call the provider-neutral `IRepositoryContextProvider` with a project id, optional branch, query,
token budget, and optional path hints. The provider returns bounded text, the selected commit, per-file token/truncation
metadata, and an omitted-file count. It does not expose the clone path.

## Flow

```mermaid
sequenceDiagram
    participant User
    participant API
    participant DB
    participant Broker as RabbitMQ
    participant Worker
    participant Remote as HTTPS Git host
    participant Agent
    participant Provider as Context provider
    User->>API: Link/update, request sync, or move a task to Done
    API->>DB: Commit RepositoryLink and queued state
    API->>Broker: SyncRepository (repository-sync)
    Broker->>Worker: typed message, prefetch 1
    Worker->>DB: Load current project and link
    Worker->>Remote: Read-only clone/fetch
    Worker->>DB: Save success and branch snapshot
    Agent->>Provider: IRepositoryContextProvider request
    Provider->>Worker: Read local object database (same worker process)
    Worker-->>Provider: Bounded context snapshot
    Provider-->>Agent: Context, commit, files, omitted count
```

The `repository-sync` queue also carries `DeleteRepositoryClone` after unlink. Its `repository-sync.dlq` follows the existing
RabbitMQ retry conventions. Publishing occurs after the database unit of work commits (ADR 0104). Every sync is a fresh depth-1
bare clone of the remote branches into `<Git__ClonesRoot>/<projectId>/<linkId>.new`, swapped in for
`<Git__ClonesRoot>/<projectId>/<linkId>` on success (ADR 0107); no working tree is created. The Worker records the
default branch and a capped snapshot of branch names, commit ids, and dates so the API can serve branch listings without
mounting the clone volume.

The replaced clone stays as `<linkId>.old` when the sync moved a branch, so a pipeline run that started before the sync still finds its base
commit (ADR 0160). Only one is kept, and it is deleted with the link, on a new address and on "Repository too large".

## Sync when a task is done

Besides link, update and "Sync now", every move of a task into Done queues a sync of the project's repository: work that was just
finished has usually been merged, so the agents should read it. The in-process handler `QueueRepositorySyncOnTaskDone` reacts to
`TaskStatusChanged` with `To = Done`:

| State of the project | What happens |
|---|---|
| Archived, or no repository link | Nothing |
| Link Queued or Syncing, and not stale | Coalesced: the link is not written, nothing is published; the timeline entry says `coalesced` (ADR 0161) |
| Any other link (never synced, Succeeded, Failed, or a stale Queued/Syncing) | The link goes to Queued with `Project.MarkSyncQueued`, the command of the manual sync, and one `SyncRepository` is published |

- The link changes in the unit of work of the move; the message leaves after the commit through `IPostCommitMessages`
  ([messaging.md](messaging.md), ADR 0159).
- Coalescing is the only throttle: several tasks closed at once produce one sync. The HTTP rate limit of `SyncProjectRepository` does
  not apply. "Stale" is the rule of ADR 0103, with the event's `OccurredAt` as the current time.
- A link without a credential is queued too, because it may be a public repository. If the host does need one, the sync fails and
  the project settings show it.
- The move never fails because of the sync. If the message is lost, the link stays Queued until it is stale; then the next task
  moved to Done or the next "Sync now" queues it again.
- A sync that is already fetching may miss a merge made after the fetch; the next Done move or "Sync now" brings it.
- Agent work does not wait for this sync: the hand-over and the retry need one earlier successful sync of the link, not a finished last
  one (ADR 0160).
- Reopening a task (Done to ToDo or Backlog) queues nothing.

## Security and bounds

- Transport must be HTTPS. URL user-info, query, and fragment are rejected. Credentials are optional and encrypted at rest; the
  Worker's own HTTPS subtransport decrypts the token only when the host answers with an authentication challenge and sends it in
  the `Authorization` header of that request (ADR 0108). It never appears in a URL, the clone's config, a response or a log.
  When an update changes the URL's host or port and omits `credentials`, the stored token is dropped (review 1 R1-03).
- The configured `Git__AllowedHosts` list uses exact, case-insensitive host matching; a non-default port must be listed as
  `host:port` (R1-09). At clone time the Worker resolves the host once, rejects the sync if any address is loopback, private,
  link-local, carrier-grade NAT, unique-local IPv6, multicast, unspecified or otherwise outside the allowed public ranges
  (IPv4-mapped IPv6 judged as IPv4), and connects only to the checked addresses: the connection is pinned, so DNS rebinding
  between check and connect is not possible; TLS is still validated against the host name (ADR 0108). No proxy is used. Only
  same-host redirects on the first request are followed; any other redirect is "Host not allowed".
- Access is read-only: the implementation fetches remote refs only. It does not check out files, run hooks, recurse into
  submodules, use LFS filters, invoke Git as a subprocess, or execute repository content.
- Syncs time out after `Git__SyncTimeoutSeconds` (300 by default, at most 1500 so it stays under RabbitMQ's 30 minute consumer
  timeout; a larger value fails startup). The consumer subscribes again on a new channel when its channel shuts down. A fetched repository over `Git__MaxRepositorySizeMB`
  (500 MiB by default) is discarded. Repository context excludes binary, secret-looking, oversized, generated, and vendored
  files and stays within the caller's token budget. Repository text is data, delimited per file; it is not promoted to
  instructions. Read-only access limits what injected text can cause the system to do.
- The runtime image is `mcr.microsoft.com/dotnet/aspnet:10.0` on Ubuntu 24.04. At startup the Worker logs the loaded native
  library once (`Git library loaded: LibGit2Sharp ...`, or `The native Git library could not be loaded`); the image build itself
  does not check it (verified by hand in 3.5b: `libgit2-*.so` present, no missing shared library).

## Operational limitation

Clone synchronization is serialized within one Worker instance. Multiple Worker instances do not share a distributed per-link
lock, so deployments must run one repository-sync consumer until distributed coordination is added. The named `repos` volume
is mounted only in the Worker; local development can use a temporary directory instead.
