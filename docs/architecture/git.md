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
    User->>API: Link/update, or request sync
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
RabbitMQ retry conventions. Publishing occurs after the database unit of work commits (ADR 0104). The clone store is a bare,
mirror-like local repository under `<Git__ClonesRoot>/<projectId>/<linkId>`; no working tree is created. The Worker records the
default branch and a capped snapshot of branch names, commit ids, and dates so the API can serve branch listings without
mounting the clone volume.

## Security and bounds

- Transport must be HTTPS. URL user-info, query, and fragment are rejected. Credentials are optional, encrypted at rest, and
  passed only through LibGit2Sharp's credentials callback; they never appear in responses or logs.
- The configured `Git__AllowedHosts` list uses exact, case-insensitive host matching. At clone/fetch time the Worker resolves
  the host and rejects loopback, private, link-local, carrier-grade NAT, unique-local IPv6, multicast, unspecified, and Docker
  bridge addresses. Redirects to another host are not followed. A host's DNS result can change after validation; the transport
  does not pin its connection to the checked address, so DNS rebinding remains a residual risk (ADR 0110).
- Access is read-only: the implementation fetches remote refs only. It does not check out files, run hooks, recurse into
  submodules, use LFS filters, invoke Git as a subprocess, or execute repository content.
- Syncs time out after `Git__SyncTimeoutSeconds` (300 by default). A fetched repository over `Git__MaxRepositorySizeMB`
  (500 MiB by default) is discarded. Repository context excludes binary, secret-looking, oversized, generated, and vendored
  files and stays within the caller's token budget. Repository text is data, delimited per file; it is not promoted to
  instructions. Read-only access limits what injected text can cause the system to do.
- The runtime image is `mcr.microsoft.com/dotnet/aspnet:10.0` on Ubuntu 24.04. Its native LibGit2Sharp library is checked in
  the worker image build verification.

## Operational limitation

Clone synchronization is serialized within one Worker instance. Multiple Worker instances do not share a distributed per-link
lock, so deployments must run one repository-sync consumer until distributed coordination is added. The named `repos` volume
is mounted only in the Worker; local development can use a temporary directory instead.
