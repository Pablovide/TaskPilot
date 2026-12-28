# TaskPilot architecture overview

## System boundaries and dependencies

Hosts compose Domain services and Infrastructure adapters. Domain owns aggregates, application logic, and provider-neutral ports; Infrastructure implements persistence and external adapters. API handles synchronous HTTP requests. Worker is a separate host for queued long-running agent work.

Since ADR 0066 each layer is two projects. `TaskPilot.Domain.Contracts` (model, value objects, events, `Result`, ports, read models) has no project or package references. `TaskPilot.Domain.Impl` (application services, `AddDomain()`) references it plus Microsoft.Extensions.DependencyInjection.Abstractions. `TaskPilot.Infrastructure.Contracts` (options, outcomes, `IDemoDataSeeder`, `IDependencyProbe`) references Domain.Contracts. `TaskPilot.Infrastructure.Impl` (EF Core, repositories, migrations, RabbitMQ and identity adapters) references both contracts projects plus the EF Core Npgsql (PostgreSQL) provider, EF Core design-time tooling, Identity.Core and RabbitMQ.Client. `TaskPilot.Api` and `TaskPilot.Worker` reference all four. The Domain projects have no reference to EF Core, Microsoft.Extensions.AI, RabbitMQ.Client, or LibGit2Sharp. Source namespaces stay `TaskPilot.Domain.*` and `TaskPilot.Infrastructure.*`.

All projects target net10.0 with nullable and implicit usings enabled, warnings as errors, and latest-recommended analysis. Package versions are centrally managed in `src/Directory.Packages.props`.

```mermaid
flowchart LR
  Api[TaskPilot.Api host] --> DImpl[Domain.Impl services]
  Api -->|composition| IImpl[Infrastructure.Impl]
  Worker[TaskPilot.Worker host] --> DImpl
  Worker -->|composition| IImpl
  DImpl --> DC[Domain.Contracts]
  IImpl -->|implements ports| DC
  IImpl --> IC[Infrastructure.Contracts]
  IC --> DC
  IImpl --> SQL[(PostgreSQL / EF Core)]
```

## Components

```mermaid
flowchart LR
  Web[Web client] -->|HTTP| Api[Api]
  Api --> Domain[Domain model and services]
  Worker[Worker host] --> Domain
  Domain --> Ports[Domain-owned ports]
  Ports -.implemented by.-> Infra[Infrastructure adapters]
  Infra --> SQL[(PostgreSQL)]
  Api --> MQ[(RabbitMQ)]
  Worker --> MQ
  Api --> Ollama[Ollama]
  Worker --> Ollama
  Api -->|child process| CliA[Claude Code CLI in the api image]
  Worker -->|child process| CliW[Claude Code CLI in the worker image]
  CliA -->|HTTPS| Anthropic[Anthropic]
  CliW -->|HTTPS| Anthropic
  Worker --> LLM[Commercial API provider, phase 2]
  Worker --> Git[Git remote]
```

The RabbitMQ adapter (dispatcher, topology, Worker consumer) exists since task 2.7. Since task 3.5a phase 1 the LLM layer is real (ADRs 0094-0100): `ILlmClient` is implemented over Microsoft.Extensions.AI `IChatClient` in Infrastructure.Impl, the factory picks the provider from the singleton `AiProviderConfig`, Ollama is served by OllamaSharp, and secrets are protected with AES-GCM; the Api calls it today only for `TestAiProvider`, the Worker's agent stages call it from 3.6/3.7. The commercial provider (Anthropic API) arrives in phase 2 of 3.5a. Since task 3.5b the Git adapter is real (ADRs 0103-0111, [git.md](git.md)): the Api links a repository and publishes `SyncRepository` / `DeleteRepositoryClone` on the `repository-sync` queue after commit; the Worker's `RepositorySyncConsumer` runs `RepositorySyncHandler` (Domain.Impl), which drives the LibGit2Sharp clone store (shallow bare clone over a pinned HTTPS subtransport with the address filter) and persists the sync state and branch snapshot; `IRepositoryContextProvider` (Worker only) builds the bounded context for the agents from the clone. Since task 3.6 the Worker executes agent runs (ADRs 0113-0122, [agents/analyst.md](agents/analyst.md)): `AgentRunConsumer` delegates each `RunAgentRun` to the generic `AgentRunExecutor` (Domain.Impl: attempt check, Start committed before any call, heartbeat, cancellation watcher, run timeout, outcome mapping), which resolves an `IAgentRunHandler` by run kind (the `AnalystRunHandler` today; 3.8 adds the pipeline handler) and gives it the `PromptBuilder` (delimited sections with budgets, a reserved `memory` section for 3.7) and the `StructuredCallHelper` (retries, backoff, per-attempt usage); the hosted `AgentRunSweeper` re-publishes stale Queued runs and interrupts Running runs whose heartbeat is stale. The runtime logs through the `IAgentRunLog` port (Infrastructure, ILogger). Microsoft.Extensions.AI, OllamaSharp and LibGit2Sharp types stay outside Domain (a convention test checks it). Since tasks 3.7/3.8 the Worker also runs the minimal agent pipeline (ADRs 0123-0134, [agents/pipeline.md](agents/pipeline.md)): `PipelineRunHandler` (planner -> implementer -> reviewer, review loop of 3) reads the task, its memory (`ITaskMemoryProvider`: hand-overs and run summaries) and the clone through the read-only `IRepositoryFileReader` (LibGit2Sharp, Worker only), validates structured edits in memory (`EditSet`) and stores a unified diff as the run's change proposal; each stage is committed in a side scope (`RecordStageAsync`). The run writes nothing to Git. When the project allows agents to push, a succeeded run also creates an `AgentDelivery` (ADRs 0164-0168): the Worker applies the stored edits again, checks that they give the reviewed patch, pushes one commit to the working branch through a pinned transport that accepts only that ref, and opens or reuses a pull request on GitHub, GitLab or Bitbucket. Otherwise a person downloads the patch (`DownloadAgentRunProposalPatch`) and applies it.

The `ClaudeCodeCli` provider (ADRs 0145-0151, [ai-claude-code-cli.md](ai-claude-code-cli.md)) is a second `ILlmClient`: the Api (TestAiProvider) and the Worker (agent runs) run the Claude Code CLI as a child process without tools, and the CLI calls Anthropic. It is used only when an administrator selects it; task text, comments and repository context then leave the installation.

## Deployment

The current `docker-compose.yml` defines web, api, worker, postgres, rabbitmq (management image, health-checked, `taskpilot-rabbitmq-data` volume) and one-shot db-init services; the optional `ai` profile adds `ollama` (pinned image, `taskpilot-ollama-data` model volume, health-checked with `ollama list`) and the one-shot `ollama-pull` (ADR 0100). Neither api nor worker depends on Ollama: a stopped provider is a runtime condition that `TestAiProvider` reports. Every long-running service has a health check and `depends_on` waits for `service_healthy`. The Worker waits for RabbitMQ and db-init and serves `/health` (database and RabbitMQ checks) on 8081. Since 3.5b the Worker also consumes `repository-sync` and owns the named volume `repos` (Git clones at `Git__ClonesRoot`, mounted only in the worker; the Api never runs Git). Published ports are bound to `127.0.0.1` (development only).

```mermaid
flowchart TB
  Browser --> Web[web :3000]
  Web -->|rewrite /api/*, destination fixed at image build| Api[api :8080]
  Api --> SQL[(postgres :5432)]
  Worker[worker, health :8081] --> SQL
  DbInit[db-init one-shot] --> SQL
  Worker --> MQ[(rabbitmq :5672 / UI :15672)]
  Api -.profile ai.-> Ollama[ollama :11434]
  Worker -.profile ai.-> Ollama
  Pull[ollama-pull one-shot] -.profile ai.-> Ollama
```

The api and worker images carry the Claude Code CLI at a pinned version (`/usr/local/bin/claude`, auto-update off, run by the non-root user; ADR 0151). With the `ClaudeCodeCli` provider both containers need outbound HTTPS to Anthropic.

PostgreSQL uses a persistent `taskpilot-pg-data` volume and creates the `taskpilot` database on first start. db-init waits for PostgreSQL health and applies the scripts from `db/init` with `psql`.

## Request flows

### Sign-in and authenticated request (same origin)

The browser only talks to the web origin. Next.js rewrites `/api/:path*` to `${API_INTERNAL_URL}/api/:path*` (server-side env, no CORS in the Api), so the
`tp_refresh` cookie (HttpOnly, SameSite=Strict, `Path=/api/v1/auth`) is first-party. The access token lives in browser memory only. Details: [auth.md](auth.md),
ADRs 0046-0050 and 0056-0057.

```mermaid
sequenceDiagram
  actor U as User
  participant B as Browser (in-memory token)
  participant N as Next.js (rewrite /api/*)
  participant A as Api
  participant DB as PostgreSQL
  U->>B: Open app
  B->>N: POST /api/v1/auth/refresh (cookie tp_refresh, X-Requested-With)
  N->>A: Proxied request
  A->>DB: Find hash, rotate token
  A-->>B: 200 AuthSession + new Set-Cookie (or 401, then /login)
  B->>N: GET /api/v1/projects (Authorization: Bearer)
  N->>A: Proxied request
  A->>A: Validate JWT, apply policy and membership
  A->>DB: Read model query
  A-->>B: 200 JSON (401 -> refresh once, retry once)
```

### Synchronous command

```mermaid
sequenceDiagram
  actor U as User
  participant W as Web
  participant A as Api
  participant S as Domain service
  participant R as Domain repository port
  participant I as Infrastructure adapter
  participant DB as PostgreSQL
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
  DB-->>I: Committed
  I-->>S: Saved
  S-->>A: Result
  A-->>W: HTTP response
  W-->>U: Result
```

### Authorization on every request (task 3.2)

The fallback policy requires an authenticated user; `[AllowAnonymous]` opens only login, refresh and logout; Administrator operations
carry the `AdminOnly` policy (a member gets 403 `Auth.AdminRequired`). ProjectAccess operations are checked inside the application
service by `ProjectAccessGuard` (Domain.Impl): admin always, member only through a team granted on the project, and a missing or
inaccessible project, task or team answers the same 404 (ADR 0033). List reads apply the same rule as an SQL filter
(`ProjectVisibility`). `AuthorizationParityTests` pins every action's level to the contract's `x-authz` (ADRs 0072, 0074).

### Task write with optimistic concurrency (task 3.1)

Board and task writes (`TasksController`, `CommentsController`) follow the synchronous command flow with three additions
(ADRs 0039, 0070): the Api parses `If-Match` (`IfMatchHeader`: missing 428, malformed 400) before calling the Domain.Impl command
service; the service goes through `TaskWriteGuard` (load task, project access 404, archived 409, expected version 412 before any
domain rule), runs the `TaskItem` command and saves through `IOptimisticUnitOfWork` with the expected version as the original
`Version` token, so the UPDATE is conditional and a race also answers 412 (append-only writes retry up to 3 times, then 409
`Concurrency.Conflict`); after the commit the service re-reads the task through `ITaskReadStore`, so the response body and `ETag`
are exactly what `GetTask` and the board return.

```mermaid
sequenceDiagram
  participant A as Api controller
  participant S as Command service
  participant G as TaskWriteGuard
  participant U as IOptimisticUnitOfWork
  participant Q as ITaskReadStore
  A->>A: IfMatchHeader.TryParse (428 / 400)
  A->>S: command(taskId, expectedVersion, CommandUser)
  S->>G: LoadAsync (404 / 409 archived / 412)
  S->>S: TaskItem command (Result)
  S->>G: SaveAsync (conditional UPDATE, 412 on race)
  S->>Q: re-read task / comment
  S-->>A: Result<read model>
  A-->>A: ToActionResult + ETag
```

Since task 3.4 the save step also writes the task timeline: `EfUnitOfWork` hands the events the `TaskItem` command raised to the
in-process `IDomainEventDispatcher` (ADR 0086), which awaits every `IDomainEventHandler` registered for the event type; the activity
handlers (ADR 0089) add one `ActivityEntry` each, and that entry is committed by the SAME `SaveChanges` as the task, so a write and its
timeline line are both saved or both lost. A handler's business failure is logged and ignored; a handler exception aborts the save.

### Attachment upload and download (task 3.4)

`UploadAttachment` (ADRs 0087, 0090) refuses an oversized body with 413 before buffering it, loads the task through the guard (404,
409 archived) BEFORE reading the file, generates the attachment id, and streams the single `file` part to `IAttachmentStorage`
(`LocalFileAttachmentStorage` under `Attachments:RootPath`, the compose volume `attachments` mounted only in the `api` service) with the
key `<projectId>/<taskId>/<attachmentId>` (never a user-supplied path). Then `TaskItem.AddAttachment` and the save run as above; when
the domain refuses or the save fails, the stored file is deleted (compensation). `DownloadAttachment` streams the file back with
`Content-Disposition: attachment` (`filename` + `filename*=UTF-8''`), the stored content type, `X-Content-Type-Options: nosniff` and
`Content-Length`; the web downloads it as a blob through the authenticated request wrapper.

### AI provider call (task 3.5a phase 1)

An administrator saves the provider (`ConfigureAiProvider`: the API key, when given, is AES-GCM protected before it reaches the domain;
`AiProviderConfigChanged` clears the client cache in the same process) and presses "Test connection" (`TestAiProvider`, 5 per minute per
administrator). The service asks `ILlmClientFactory` for the client of the saved configuration; `MeaiLlmClient` sends ONE structured
call (system prompt, messages, `MaxOutputTokens`, temperature, the JSON schema of the output record as the provider's structured-output
format) through `IChatClient` with a timeout linked to the caller's token, validates the raw JSON against the schema, binds it with the
strict `LlmJson` options and returns `LlmResult<T>`: the value with raw text, token usage (estimated when the server omits it) and model,
or an `LlmFailure` (`Llm.InvalidOutput` with the raw text, `ProviderUnavailable`, `RateLimited`, `ModelNotAvailable`, `ContextTooLarge`,
`ProviderNotSupportedYet`). The test maps a failure to a fixed sanitized message; no prompt, output, endpoint or exception text leaves
the server. The same client serves the agent stages of 3.6/3.7, which own the retry loop and record model and cost on the activity entry.

### Client write path: optimistic board move (task 3.3)

The web client is the other half of the flow above (ADR 0080, board drag and drop ADR 0082, task detail writes ADR 0084). Every task
write sends `If-Match: "<version>"`: on the board the version is the card's `version` from `GetBoard`; on the task detail it is the
`ETag` header `GetTask` returned, kept in the TanStack Query data. A drop is first checked against `web/src/lib/board/transitions.ts`
(the only client mirror of `TaskTransitions.ForDrag`, feedback only); an invalid target sends no request. A valid drop computes a
fractional `position` from the neighbours (`position.ts`), then `useMoveTask` cancels the board queries, snapshots the board, moves the
card in the cache and sends `MoveTask` (another column) or `UpdateTask { position }` (same column, merge patch). The response version
replaces the card's version in the cache, so a second drag of the same card does not answer 412; any error (409 transition or blocked,
412 stale version, 404 access revoked, network) restores the snapshot and shows a message in the shared `role="status"` region; 412 and
409 refetch the board, 404 navigates to `/projects`. The server stays the authority for every rule.

```mermaid
sequenceDiagram
  participant U as User (drag / keyboard / Move to)
  participant B as Board (dnd-kit)
  participant T as transitions.ts
  participant C as Query cache
  participant A as Api (via Next proxy)
  U->>B: drop card on column / index
  B->>T: canDrop(card, to)
  alt not allowed
    T-->>B: reason (announced, no request)
  else allowed (score / assignee dialog first when required)
    B->>C: cancel board queries, snapshot, move card
    B->>A: MoveTask or UpdateTask, If-Match "<card.version>"
    alt 2xx
      A-->>C: Task + ETag -> card.version updated, board refetched
    else 409 / 412 / 404 / network
      A-->>C: restore snapshot, message, refetch (404 -> /projects)
    end
  end
```

### Agent hand-over and pipeline run (tasks 3.6-3.8)

```mermaid
sequenceDiagram
  actor U as Member
  participant A as Api
  participant DB as PostgreSQL
  participant Q as RabbitMQ
  participant W as Worker
  participant L as Ollama (LLM)
  participant C as Clone store (read-only)
  U->>A: AssignTask {kind: Agent, instruction, branch, contextNote}
  A->>A: guard, 400s, P3 pre-checks (archived, provider, sync, status, blocked, active run)
  A->>DB: Reassign + AgentRun.Queue(Pipeline) in one unit of work
  A-->>Q: RunAgentRun after commit
  A-->>U: 202 + run (Location GetAgentRun)
  Q-->>W: RunAgentRun(AgentRunId, Attempt)
  W->>DB: Start() committed (row 1: task ToDo -> Doing)
  W->>C: Resolve base commit (working branch head or default head)
  loop planner, implementer, reviewer (review loop <= 3)
    W->>C: Repository context / files to change at the base commit
    W->>L: Structured stage request (memory, task, plan, diff...)
    L-->>W: Stage output and usage (usage committed per attempt)
    W->>DB: RecordStageAsync in a side scope
  end
  W->>DB: Succeed(ChangeProposal: plan, diff, edits) or Escalate / Fail
  Note over DB: in-process handlers in the same unit of work: run summary (task memory), row 2 Doing -> Review,<br/>row 4 back to Backlog and to the delegator, row 5 flag blocked, activity entries
  U->>A: GetAgentRunProposal / DownloadAgentRunProposalPatch (text/x-diff)
```

The AgentRun row remains authoritative; message delivery is a trigger and must be idempotent. Cancellation is cooperative (watcher during a call, checks between stages); a Worker crash is recovered by the sweeper and the run resumes at `NextStage` from the recorded stage outputs. A person applies the patch, or, with agent push on, a delivery pushes it and opens a pull request; the approval is the review of that pull request, and TaskPilot never merges. See [messaging](messaging.md), [agent run state machine](state-machines/agent-run.md) and [task status](state-machines/task-status.md).

## Module map

| Module | Aggregate roots and notable children | Domain-owned ports |
|---|---|---|
| Identity | User (RefreshToken), Team (TeamMember) | IUserRepository, ITeamRepository |
| Projects | Project (ProjectAccess, RepositoryLink) | IProjectRepository |
| Tasks | TaskItem (Comment, Attachment, TaskLink, Reassignment, Checkpoint, TaskSummary); ActivityEntry | ITaskItemRepository, IActivityEntryRepository |
| Agents | AiProviderConfig; RefinementRound (RefinementQuestion); AgentRun (StageExecution, ChangeProposal); AgentDelivery | IAiProviderConfigRepository, IRefinementRoundRepository, IAgentRunRepository, IAgentDeliveryRepository, IRepositoryWriter (Worker), IPullRequestClient (Worker), IRepositoryContextProvider, IRepositoryFileReader (Worker), IAgentRunLog |

Ports return TaskPilot-owned aggregates, IDs, value objects, and standard .NET types. Infrastructure translates provider and persistence types. Aggregate namespaces are pluralised to avoid collision with aggregate type names; shared value objects including Role, Score, TaskNumber, BranchName, and ReadyRefinement live in Common. `TaskStatus` keeps its domain name; consumers needing it use a type alias.

## Where the detail lives

AgentRun rules are in [agent-run.md](state-machines/agent-run.md). Task transitions and refinement are in [task-status.md](state-machines/task-status.md) and [refinement-round.md](state-machines/refinement-round.md). Structured LLM calls, outputs, the built adapter and its error table are in [ai-layer.md](ai-layer.md). Dispatch, redelivery, the sweep and domain event dispatch are in [messaging.md](messaging.md). Implemented today: the `AgentRun` machine (`Interrupt`, `EscalationKind`), `TaskTransitions`, the LLM and messaging ports, domain event dispatch in `EfUnitOfWork` with the in-process dispatcher and the activity handlers (task 3.4), the local attachment storage, and the LLM client with the Ollama provider (3.5a phase 1). The commercial provider is 3.5a phase 2, the Git adapter 3.5b, agent handlers 3.6 / 3.7.
