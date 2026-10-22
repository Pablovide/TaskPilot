# Flow: repository link

Configures the read-only git repository of a project (ADR 0009). Operations are in `docs/api/modules/projects.yaml`. Credentials are write-only (R10); reads expose `hasCredentials` only. Members of a team with access and administrators can both configure the repository (R4).

## Link, update, unlink

```mermaid
sequenceDiagram
    actor Web
    participant Api
    participant Domain
    participant SQL Server

    Web->>Api: LinkProjectRepository { url, defaultBranch, credentials }
    Api->>SQL Server: load Project and caller's teams
    alt caller has no access and is not Administrator
        Api-->>Web: 404 Common.NotFound (R4, Projects.NoAccess masked)
    end
    Api->>Api: protect credentials (ISecretProtector, ADR 0022)
    Api->>Domain: Project.LinkRepository(url, defaultBranch, credential, role, teams)
    alt invalid input
        Domain-->>Api: Projects.RepositoryUrlInvalid or Common.BranchNameInvalid
        Api-->>Web: 400 problem+json
    else already linked
        Domain-->>Api: Projects.RepositoryAlreadyLinked
        Api-->>Web: 409 problem+json
    else linked
        Api->>SQL Server: save
        Api-->>Web: 201 RepositoryLink { hasCredentials }
    end

    Web->>Api: UpdateProjectRepository { url, defaultBranch, credentials? }
    Api->>Domain: Project.UpdateRepositoryLink(url, defaultBranch, credential, role, teams)
    Note over Domain: new URL resets lastSyncedAt; credential is replaced, omitted means removed
    alt not linked
        Domain-->>Api: Projects.RepositoryNotLinked
        Api-->>Web: 404 problem+json
    else updated
        Api->>SQL Server: save
        Api-->>Web: 200 RepositoryLink
    end

    Web->>Api: UnlinkProjectRepository
    Api->>Domain: Project.UnlinkRepository(role, teams)
    Api->>SQL Server: save
    Api-->>Web: 204
```

## Read and sync

```mermaid
sequenceDiagram
    actor Web
    participant Api
    participant Worker
    participant Domain
    participant SQL Server

    Web->>Api: GetProjectRepository
    Api->>SQL Server: load Project
    Api-->>Web: 200 RepositoryLink { hasCredentials, lastSyncedAt }

    Note over Worker: when an agent run reads the repository
    Worker->>Domain: Project.RecordSync(now)
    Worker->>SQL Server: save lastSyncedAt
```

`Project.RecordSync` is called only by the worker and has no endpoint.
