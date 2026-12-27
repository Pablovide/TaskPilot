# Git repository access

A project can link one HTTPS Git repository. The API stores the link and publishes work; only the Worker accesses
Git: it reads every linked repository, and it writes the agents' commits when the project allows it (see [Write path](#write-path)). Agents in tasks 3.6/3.7 call the provider-neutral `IRepositoryContextProvider` with a project id, optional branch, query,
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
default branch, the branch that HEAD of the remote names (from the advertisement; none when the remote does not say it), and a capped snapshot of branch names, commit ids, and dates so the API can serve branch listings without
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
- A sync is read-only: it fetches remote refs only, and its transport cannot push. Neither a sync nor a push checks out files, runs hooks, recurses into
  submodules, uses LFS filters, invokes Git as a subprocess, or executes repository content.
- Syncs time out after `Git__SyncTimeoutSeconds` (300 by default, at most 1500 so it stays under RabbitMQ's 30 minute consumer
  timeout; a larger value fails startup). The consumer subscribes again on a new channel when its channel shuts down. A fetched repository over `Git__MaxRepositorySizeMB`
  (500 MiB by default) is discarded. Repository context excludes binary, secret-looking, oversized, generated, and vendored
  files and stays within the caller's token budget. Repository text is data, delimited per file; it is not promoted to
  instructions. What injected text can reach is limited to one reviewed commit on a working branch ([Threat notes](#threat-notes)).
- The runtime image is `mcr.microsoft.com/dotnet/aspnet:10.0` on Ubuntu 24.04. At startup the Worker logs the loaded native
  library once (`Git library loaded: LibGit2Sharp ...`, or `The native Git library could not be loaded`); the image build itself
  does not check it (verified by hand in 3.5b: `libgit2-*.so` present, no missing shared library).

## Write path

With `RepositoryLink.AllowAgentPush` on, a succeeded pipeline run is delivered as one commit on the task's working branch (ADR 0164). Three
parts do the Git work, all in the Worker only:

| Part | What it does |
|---|---|
| `IDeliveryChangeBuilder` (Domain.Impl) | Applies the stored edits to the base files again and checks that they render the stored patch |
| `IRepositoryWriter` (`Git/Push/RepositoryWriter`) | Builds the commit on the clone and pushes it, or reads the head of one branch |
| `PinnedPushSubtransport` | Sends exactly one allowed receive-pack command and nothing else (ADR 0165) |

```mermaid
sequenceDiagram
    participant Flow as Delivery flow
    participant Builder as Change builder
    participant Writer as Repository writer
    participant Clone as Clone store
    participant DB
    participant Remote as HTTPS Git host
    opt A commit id is already saved
        Flow->>Writer: ReadHead(branch)
        Writer->>Remote: receive-pack advertisement
        Writer-->>Flow: head; the saved id means already pushed
    end
    Flow->>Builder: Build(run)
    Builder->>Clone: Read base files
    Builder-->>Flow: Net changes, or PatchMismatch / BaseNotAvailable / CiFileRefused
    Flow->>Writer: Push(request, saveCommit)
    Writer->>Writer: Default branch of link and remote, CI files and host once more
    Writer->>Clone: Hold the link, find the base (current, then previous clone)
    Writer->>Writer: Compare old bytes, build tree and commit in <linkId>.push
    Writer->>DB: saveCommit(id)
    Writer->>Remote: receive-pack advertisement (token only after a challenge)
    alt Head missing or at the base
        Writer->>Remote: One command and the pack
        Remote-->>Writer: ok, or ng and the head is read again
    else Head is the new commit
        Writer->>Writer: Already pushed
    else Any other head
        Writer->>Writer: BranchMoved, nothing sent
    end
    Writer->>Clone: Delete the workspace, release the link
    Writer-->>Flow: Commit id, or a failure code
```

- **Commit.** One per run, parent = base commit, author and committer `TaskPilot Agent <Git__CommitEmail>`, date = the proposal's creation in
  UTC. The message is the stored subject, an empty line, `Agent run: <id>` and `Model: <model>`. In subject and model name, what a
  host would act on is broken: mentions, issue references, addresses, commands that skip the CI (ADR 0166). The same delivery therefore always has the
  same commit id, and a retry after a crash finds its commit instead of adding another.
- **Tree.** Built in the object database. Modes are kept, new files are 100644, a folder disappears with its last file. CRLF and a byte order
  mark stay as they are.
- **Workspace.** `<Git__ClonesRoot>/<projectId>/<linkId>.push` is a temporary bare repository that borrows the objects of the clone; the clone
  is only read. The next push, sync or delete of the link removes one that a crash left.
- **Lock.** A push and a sync of one link never run at the same time. `saveCommit` runs under the lock, directly before the first request; when it
  throws, nothing is sent.

| Setting | Default | Meaning |
|---|---|---|
| `Git__PushTimeoutSeconds` | 120 (1 to 600) | Limit of the network part of one push, its two retries included |
| `Git__CommitEmail` | `agent@taskpilot.invalid` | One plain address; it is part of the commit id |

### Failures

| What happens | Code | Retried by the writer |
|---|---|---|
| The branch is at another commit, before or during the push | `BranchMoved` | No |
| The server refuses the ref and the branch did not move (protected branch, hook, base lost on the server) | `PushRejected` | No |
| The working branch is the default branch of the link, or of the remote at the last sync | `DefaultBranchRefused` | No |
| The change has a CI file | `CiFileRefused` | No |
| The base commit is in neither clone | `BaseNotAvailable` | No |
| The edits render another patch, or a file at the base has other bytes, or a path is no plain file | `PatchMismatch` | No |
| 401, or a token that this installation cannot decrypt | `AuthenticationFailed` | No |
| 403 | `PermissionDenied` | No |
| 404, 410 | `RepositoryNotFound` | No |
| Host not in the allow-list, or a blocked address | `HostNotAllowed` | No |
| 413, a request over `Git__MaxRepositorySizeMB`, an answer over 16 MB | `RepositoryTooLarge` | No |
| Connection problem, 5xx, a redirect, an answer that is not the protocol | `NetworkError` | Twice |
| `Git__PushTimeoutSeconds` is over | `TimedOut` | No |
| The Worker stops, or its own disk fails | An exception, no code | No; the flow starts another attempt |

After `NetworkError` and `TimedOut` the commit may be on the remote. That is safe: the id is saved, and the next attempt finds it.

### Threat notes

- **The repository's own CI may run on the push, before a person has read the code.** TaskPilot cannot prevent that. It refuses to edit the CI
  files (`.github/`, `.gitlab/`, `.circleci/`, `.buildkite/`, `.woodpecker/`, `.gitlab-ci.yml`, `bitbucket-pipelines.yml`, `.travis.yml`,
  `Jenkinsfile`, `azure-pipelines.yml`, `.drone.yml`, `.woodpecker.yml`, `appveyor.yml`, `.appveyor.yml`, at any depth and in any case), but a workflow that already
  exists can run a build script, a test or a package hook that the agent changed, with the secrets that the workflow gets. Use a protected
  environment or manual approval for branches of agents, and give their workflows no secrets.
- **What an agent can still change:** `CODEOWNERS` outside `.github/` and `.gitlab/`, `.gitmodules`, build scripts, package manifests, Dockerfiles,
  actions kept in other folders (`actions/x/action.yml`), and CI files under a name that the service was configured to read. Review them like
  code that runs.
- **The default branch of the remote** is known from the last sync. Protect it on the host as well.
- **Injected text** in a task or a file can influence the change. It cannot choose the branch, the parent, the repository or the number of
  commits, and what is pushed is byte for byte the patch that the reviewer agent saw and that people can read.
- **The token** is decrypted only after the host asked for it, goes only into the `Authorization` header for the linked host, and is in no
  exception, result or log line. Text of the server is logged at Debug only, with the token removed.
- **A hostile caller inside the process** still meets the transport: one command, one ref, from missing or the base to the one commit.
  Another ref, a delete, a tag, a second command or a fetch session is refused before anything is sent.
- **A push follows no redirect,** not even on the same host. A renamed repository keeps syncing but cannot be pushed to until its link has the
  new address.

### Test hosts

`Git__TestHosts`, `Git__TestCertificateAuthority` and `Git__TestApis` let the end-to-end tests use simulated hosts inside the compose
network. They work in Development only; anywhere else the Api and the Worker refuse to start (ADR 0166).

## Operational limitation

Clone synchronization is serialized within one Worker instance. Multiple Worker instances do not share a distributed per-link
lock, so deployments must run one repository-sync consumer until distributed coordination is added. The named `repos` volume
is mounted only in the Worker; local development can use a temporary directory instead.
