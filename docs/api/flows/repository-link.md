# Flow: repository link

Configures the git repository of a project (ADR 0103). TaskPilot only reads it unless `allowAgentPush` is on (ADR 0164). Operations are in `docs/api/modules/projects.yaml`. Credentials are write-only (R10); reads expose `hasCredentials` only. Members of a team with access and administrators can both configure the repository (R4).

## Link, update, unlink

```mermaid
sequenceDiagram
    actor Web
    participant Api
    participant Domain
    participant SQL as PostgreSQL
    participant Broker as RabbitMQ repository-sync

    Web->>Api: LinkProjectRepository { url, defaultBranch, credentials? }
    Api->>SQL: load Project and caller's teams
    alt caller has no access and is not Administrator
        Api-->>Web: 404 (R4, Projects.NoAccess masked)
    end
    Api->>Domain: RepositoryUrl.Create(url), IRepositoryUrlPolicy.EnsureAllowed(url)
    alt invalid URL, scheme, host or branch
        Api-->>Web: 400 problem+json
    end
    Api->>Api: protect credentials (ISecretProtector, ADR 0022)
    Api->>Domain: Project.LinkRepository(...), Project.MarkSyncQueued(linkId)
    alt already linked
        Api-->>Web: 409 Projects.RepositoryAlreadyLinked
    else linked
        Api->>SQL: save
        Api->>Broker: SyncRepository (after the commit)
        Api-->>Web: 201 RepositoryLink { hasCredentials, syncStatus Queued }
    end

    Web->>Api: UpdateProjectRepository { url, defaultBranch, credentials? }
    Note over Api,Domain: credentials omitted = keep (dropped on a host or port change), null or blank = clear, string = replace
    Api->>Domain: Project.UpdateRepositoryLink(url, defaultBranch, credentialUpdate, role, teams)
    alt not linked
        Api-->>Web: 404 Projects.RepositoryNotLinked
    else something changed
        Api->>Domain: Project.MarkSyncQueued(linkId)
        Api->>SQL: save
        Api->>Broker: SyncRepository (after the commit)
        Api-->>Web: 200 RepositoryLink
    else nothing changed
        Api-->>Web: 200 RepositoryLink
    end

    Web->>Api: UnlinkProjectRepository
    Api->>Domain: Project.UnlinkRepository(role, teams)
    Api->>SQL: save (credential and branches deleted)
    Api->>Broker: DeleteRepositoryClone (after the commit)
    Api-->>Web: 204
```

## Sync and read

```mermaid
sequenceDiagram
    actor Web
    participant Api
    participant SQL as PostgreSQL
    participant Broker as RabbitMQ repository-sync
    participant Worker
    participant Remote as Git remote

    Web->>Api: SyncProjectRepository
    alt project archived
        Api-->>Web: 409 Projects.Archived
    else already Queued or Syncing and not stale (syncStale false)
        Api-->>Web: 202 current RepositoryLink
    else
        Api->>SQL: MarkSyncQueued, save
        Api->>Broker: SyncRepository (after the commit)
        Api-->>Web: 202 RepositoryLink, Location
    end

    Broker->>Worker: SyncRepository { projectId, linkId, requestedAt }
    Worker->>SQL: load Project, MarkSyncStarted(linkId), save (stale link id: ack, nothing else)
    Worker->>Remote: read-only clone or fetch
    Worker->>SQL: reload, RecordSyncSucceeded(head, size, branches) or RecordSyncFailed(reason), save

    Web->>Api: GetProjectRepository (poll while Queued or Syncing)
    Api-->>Web: 200 RepositoryLink { syncStatus, lastSyncError, headCommit, repositorySizeBytes }
    Web->>Api: ListProjectRepositoryBranches
    Api->>SQL: branch snapshot
    Api-->>Web: 200 items, or 409 Projects.RepositoryNotSynced
```

`MarkSyncStarted` and the two `RecordSync*` commands are called only by the Worker and have no endpoint. None of them writes to the remote; only the delivery of an agent run does, when `allowAgentPush` is on (ADR 0164).

Review 1 (3.5b) additions: a `Queued` or `Syncing` state older than `Git:SyncTimeoutSeconds` plus a margin is stale
(`syncStale: true` in the response); Sync then queues again instead of answering with the stranded state, and the UI enables
"Sync now". The message is published and a publish failure compensated with an own timeout, never the request's cancellation.
A lost save on the link is `409 Concurrency.Conflict` for Link / Update / Unlink and a 202 with the stored state for Sync. An
update that changes the URL's host or port without `credentials` drops the stored token.
