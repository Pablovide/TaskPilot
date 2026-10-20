# TaskPilot architecture overview

## System boundaries and dependencies

Hosts compose Domain services and Infrastructure adapters. Domain owns aggregates, application logic, and provider-neutral ports; Infrastructure implements persistence and external adapters. API handles synchronous HTTP requests. Worker is a separate host for queued long-running agent work.

`TaskPilot.Domain` has exactly one project reference, Microsoft.Extensions.DependencyInjection.Abstractions. `TaskPilot.Infrastructure` references Domain. `TaskPilot.Api` references Domain and Infrastructure. `TaskPilot.Worker` references Domain and Infrastructure. These are the current project references and package dependencies in the respective csproj files; the Domain has no reference to EF Core, Microsoft.Extensions.AI, RabbitMQ.Client, or LibGit2Sharp.

`TaskPilot.Domain` targets net10.0 with nullable and implicit usings enabled, warnings as errors, and latest-recommended analysis. Package versions are centrally managed in `src/Directory.Packages.props`.

```mermaid
flowchart LR
  Api[TaskPilot.Api host] -->|Domain abstractions| Domain[TaskPilot.Domain]
  Api -->|composition| Infra[TaskPilot.Infrastructure]
  Worker[TaskPilot.Worker host] -->|Domain abstractions| Domain
  Worker -->|composition| Infra
  Infra -->|implements ports| Domain
  Infra --> SQL[(SQL Server / EF Core)]
```

## Components

```mermaid
flowchart LR
  Web[Web client] -->|HTTP| Api[Api]
  Api --> Domain[Domain model and services]
  Worker[Worker host] --> Domain
  Domain --> Ports[Domain-owned ports]
  Ports -.implemented by.-> Infra[Infrastructure adapters]
  Infra --> SQL[(SQL Server)]
  Worker -.WS5 planned dispatch.-> MQ[(RabbitMQ)]
  Worker --> Ollama[Ollama]
  Worker --> LLM[Commercial LLM provider]
  Worker --> Git[Git remote]
```

The concrete LLM, RabbitMQ, Git, and secret-protection adapters are future infrastructure work. LibGit2Sharp, Microsoft.Extensions.AI, and provider SDK types remain outside Domain. Commercial vendor selection is proposed; see ADR 0009.

## Deployment

The current `docker-compose.yml` defines web, api, worker, sqlserver, and one-shot db-init services. RabbitMQ is planned for WS5 and is not present in compose yet.

```mermaid
flowchart TB
  Web[web :3000] --> Api[api :5297 / container 8080]
  Api --> SQL[(sqlserver :1433)]
  Worker[worker] --> SQL
  DbInit[db-init one-shot] --> SQL
  Worker -.planned in WS5.-> MQ[(RabbitMQ)]
```

SQL Server uses a persistent `taskpilot-sql-data` volume. db-init waits for SQL Server health and applies scripts from `db/init`.

## Request flows

### Synchronous command

```mermaid
sequenceDiagram
  actor U as User
  participant W as Web
  participant A as Api
  participant S as Domain service
  participant R as Domain repository port
  participant I as Infrastructure adapter
  participant DB as SQL Server
  U->>W: Submit command
  W->>A: HTTP request
  A->>S: Validate and execute command
  S->>R: Load aggregate / check constraints
  R->>I: Port call
  I->>DB: EF Core query
  DB-->>I: Persisted state
  I-->>S: Aggregate
  S->>S: Apply domain behavior, return Result
  S->>R: Add or update aggregate
  S->>I: Unit of work commit
  I->>DB: Save changes
  DB-->>A: Commit result
  A-->>W: HTTP response
  W-->>U: Result
```

### Agent run (target flow)

```mermaid
sequenceDiagram
  actor U as User
  participant A as Api
  participant D as Domain
  participant DB as SQL Server
  participant W as Worker
  participant Q as RabbitMQ (planned, WS5)
  participant L as Ollama or commercial LLM
  participant G as Git remote
  U->>A: Request agent run
  A->>D: AgentRun.Queue(...)
  D->>DB: Save queued run and commit
  A-->>U: Accepted
  D-->>Q: Dispatch after commit (planned)
  Q-->>W: RunAgentRun(AgentRunId, Attempt)
  W->>DB: Load run; Start()
  loop stages until complete or escalated
    W->>L: Structured stage request
    L-->>W: Stage output and token usage
    W->>G: Read repository context / apply and inspect work
    W->>DB: RecordStage(...) and commit
  end
  W->>DB: Persist terminal status and events
```

The AgentRun row remains authoritative; message delivery is a trigger and must be idempotent. Cancellation while Running is cooperative between stages. See [messaging](messaging.md) and [agent run state machine](state-machines/agent-run.md).

## Module map

| Module | Aggregate roots and notable children | Domain-owned ports |
|---|---|---|
| Identity | User (RefreshToken), Team (TeamMember) | IUserRepository, ITeamRepository |
| Projects | Project (ProjectAccess, RepositoryLink) | IProjectRepository |
| Tasks | TaskItem (Comment, Attachment, TaskLink, Reassignment, Checkpoint, TaskSummary); ActivityEntry | ITaskItemRepository, IActivityEntryRepository |
| Agents | AiProviderConfig; RefinementRound (RefinementQuestion); AgentRun (StageExecution, ChangeProposal) | IAiProviderConfigRepository, IRefinementRoundRepository, IAgentRunRepository |

Ports return TaskPilot-owned aggregates, IDs, value objects, and standard .NET types. Infrastructure translates provider and persistence types. Aggregate namespaces are pluralised to avoid collision with aggregate type names; shared value objects including Role, Score, TaskNumber, BranchName, and ReadyRefinement live in Common. `TaskStatus` keeps its domain name; consumers needing it use a type alias.

## Planned work boundaries

WS2 documents AgentRun rules in [agent-run.md](state-machines/agent-run.md). WS3 documents task transitions and refinement in [task-status.md](state-machines/task-status.md) and [refinement-round.md](state-machines/refinement-round.md). WS4 documents structured LLM calls, outputs, and adapters in [ai-layer.md](ai-layer.md). WS5 documents dispatch, redelivery, and domain event dispatch in [messaging.md](messaging.md). These descriptions follow D3-D7 and do not add implementation claims.
