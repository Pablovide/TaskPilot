# WS1 - ADRs and architecture overview (agent: Codex)

Branch `feat/architecture-ws1`. Goal: write `docs/architecture/overview.md` and ADRs 0001-0009. Docs only, no code.

## You OWN (exclusive)

`docs/architecture/overview.md`, `docs/adr/0001-*.md` .. `docs/adr/0009-*.md`, `docs/orchestration/architecture/ws1-report.md`.
Do NOT touch anything else (not the `.gitkeep`, not code).

## ADRs to write (from existing decisions; cite domain-model.md item ids)

0001 record-architecture-decisions; 0002 layered DDD with application logic in Domain, no Application project (record the
deviation from the TFG report's table "Domain, Application, Infrastructure, API"; decision of 2026-10-07); 0003 separate Worker
host + RabbitMQ for long work; 0004 ports owned by Domain, provider-neutral types (D2); 0005 Result pattern + DomainError instead
of exceptions; 0006 pluralised aggregate namespaces and shared VOs in Common (A-1, A-3, A-4, A-5); 0007 keep the `TaskStatus`
name, alias per consumer (A-7); 0008 installation-wide AiProviderConfig singleton (A-8); 0009 read-only repository access with
LibGit2Sharp. Verify each against the code and the domain model; Status Accepted unless the sources say otherwise.

## overview.md must contain

Layer diagram with allowed references exactly as in the csproj files today (read every `*.csproj`); component diagram (web, Api,
Worker, SQL Server, RabbitMQ, Ollama / commercial LLM, Git remote); deployment diagram (docker-compose services: read
`docker-compose.yml`; mark RabbitMQ as planned, WS5 adds it); request flow for a synchronous command and for an agent run
(sequenceDiagram); module map (Identity, Projects, Tasks, Agents) with aggregates and ports (read the real ones in code). Describe
the WS2-WS5 parts only at the level of D3-D7 and link to their future documents (`state-machines/agent-run.md`,
`state-machines/task-status.md`, `state-machines/refinement-round.md`, `ai-layer.md`, `messaging.md`); do not wait for them.

## Shared context (read fully; this brief stands alone)

TaskPilot is a .NET 10 monorepo (backend in `src/`, solution `src/TaskPilot.slnx`): `TaskPilot.Domain` (entities, rules,
application logic AND ports), `TaskPilot.Infrastructure` (EF Core persistence, done), `TaskPilot.Api`, `TaskPilot.Worker`
(empty BackgroundService), `TaskPilot.Domain.Tests` (xUnit). There is NO Application project, on purpose (application logic
lives in Domain; Worker is a separate host for RabbitMQ consumers). Task 2.4 is a DESIGN task: concrete RabbitMQ, LLM, Git and
encryption clients are built later (tasks 2.7 / 3.5). Here we add only domain fixes, ports (interfaces), message/output
contracts, plus documents and Mermaid diagrams. You work in your own worktree on a branch created from `feat/architecture`.

Read first: `AGENTS.md`, `docs/domain/domain-model.md` (section 4 A-1..A-11 and "Review cycle 1 rulings"),
`docs/domain/rule-coverage.md`, `docs/db/schema.md`, `src/Directory.Build.props`, `src/Directory.Packages.props`.
Baseline: `dotnet build -c Release` 0 warnings; `dotnet test -c Release` 790 passed.

### Contract: decisions D1-D7 (do NOT revisit)

D1  Layers: Api and Worker are hosts (composition roots); Domain holds model + application services + ports; Infrastructure
    implements ports. Domain references only Microsoft.Extensions.DependencyInjection.Abstractions. No Application project.
D2  Ports are TaskPilot-owned types in Domain. Domain never references Microsoft.Extensions.AI, RabbitMQ.Client, EF Core or
    LibGit2Sharp types. Infrastructure adapters translate.
D3  AgentRun fixes (WS2):
    a. Typed escalation: new enum `EscalationKind { MissingContext, Blocked, ReviewLoopLimit, TestLoopLimit, StageLimit,
       TokenBudget }`, stored on the run (`EscalationKind?`) and carried by `AgentRunStatusChanged`. `Escalate(kind, reason,
       now)` replaces `Escalate(reason, now)`. StageOutcome.Blocked => Blocked; loop/global caps => their kinds.
    b. Token budget: a stage or usage that would exceed the budget escalates the run with `TokenBudget` inside the aggregate
       (the run never stays Running with no way forward). `AddUsage`/`RecordStage` still return a result the caller can log.
    c. Crash recovery / redelivery: new `Attempt` (int, starts at 0, ++ on Start) and `RunLimits.MaxAttempts` (default 3). New
       `Interrupt(now)`: Running -> Queued when Attempt < MaxAttempts, else Running -> Failed ("interrupted N times"). A
       pipeline run resumes at `NextStage` (recorded stages are kept). Start stays Queued -> Running only.
    d. Cancel while Running is cooperative: the worker checks status between stages (documented, no new state).
    e. Final machine: Queued -> Running | Cancelled; Running -> Succeeded | Failed | Escalated | Cancelled | Queued
       (Interrupt); terminal states final.
D4  Task transitions (WS3): close domain-model A-11.6/7/8 and A-6 "Done" as implemented today (blocked tasks cannot move
    forward but can go back; Done is terminal, no reopen; escalation for missing context only from ToDo/Doing/Review, Assignee
    and Score kept). Add a pure `TaskTransitions` policy (static, in Tasks/TaskItems) that, for (from, to), returns which
    TaskItem command a board drag maps to, or `TaskErrors.InvalidTransition`, so the API has one entry point for
    drag-and-drop. CONFIRM (ADR Proposed): a human drag Backlog -> ToDo is NOT allowed; Backlog -> ToDo only through
    PromoteToToDo (analyst or human-confirmed ready round).
D5  Cross-aggregate choreography (WS3 documents, WS5 designs the dispatch): domain events -> in-process handlers in the same
    unit of work -> ActivityEntry + follow-up commands; integration messages to RabbitMQ only for long-running work (agent
    runs). Table to produce (WS3 completes/corrects it against the code; every row names event, handler, command):
    AgentRun Running (Pipeline)   -> TaskItem.StartDoing(Agent)
    AgentRun Succeeded (Pipeline) -> TaskItem.SendToReview(Agent)
    AgentRun Succeeded (Analyst)  -> RefinementRound Evaluate / ToReadyRefinement -> PromoteToToDo
    AgentRun Escalated MissingContext -> TaskItem.EscalateForMissingContext
    AgentRun Escalated (any other)    -> TaskItem.FlagBlocked (Assignee unchanged)
    TaskBlocked                   -> active AgentRun.Cancel
    TaskReassigned Human->Agent   -> AgentRun.Queue(Pipeline)
D6  AI abstraction (WS4): one port `ILlmClient` with a single structured call:
    `Task<Result<LlmCompletion<T>>> CompleteAsync<T>(LlmRequest request, CancellationToken ct)` where LlmRequest = system
    prompt, messages, `LlmOutputSchema` (JSON schema string + type), max output tokens, temperature; LlmCompletion<T> = parsed
    value + raw text + TokenUsage + model. `ILlmClientFactory.Create(AiProviderConfig)` picks the adapter by ProviderKind.
    `ISecretProtector` (Protect/Unprotect EncryptedSecret) port. `IRepositoryContextProvider` (bounded repo context within a
    token budget) port. Agent output contracts as records in Domain: AnalystOutput (questions[], proposedScore, isReady,
    rationale) and one per pipeline stage (PlannerOutput, ArchitectOutput, ImplementerOutput (patch), ReviewerOutput (outcome,
    findings kinds), TesterOutput). Infrastructure plan (documented, NOT built): adapters over Microsoft.Extensions.AI
    IChatClient; Ollama via OllamaSharp; commercial provider via its MEAI adapter (CONFIRM which vendor: ADR Proposed). Invalid
    JSON => retry up to 2 times with the validation error appended, then the stage is Blocked.
D7  Messaging (WS5): RabbitMQ, one durable direct exchange `taskpilot.agents`, durable queue `agent-runs` (+ dead-letter
    `agent-runs.dlq`), message `RunAgentRun { AgentRunId, Attempt }` (JSON, persistent). The AgentRun row is the source of
    truth; the message only carries the id, so the consumer is idempotent (ignore if the run is terminal; Running at delivery
    => Interrupt, then Start). Publish after commit; no outbox table: a sweep at Worker startup and every N minutes
    re-publishes Queued runs older than T and Interrupts Running runs with no heartbeat (ADR records the outbox alternative and
    why it was rejected). Prefetch 1, manual ack, nack to DLQ after MaxAttempts. Port in Domain:
    `IAgentRunDispatcher.DispatchAsync(AgentRunId, int attempt, CancellationToken)`. Domain event dispatch:
    `IDomainEventDispatcher` invoked by the unit of work before clearing events (design + port only; EfUnitOfWork change is
    listed as a request to the lead, not done by workers).

### Deliverables layout (all docs under `docs/`)

docs/architecture/README.md and docs/adr/README.md are LEAD-owned indexes. Overview: docs/architecture/overview.md (WS1);
state machines: docs/architecture/state-machines/{agent-run,task-status,refinement-round}.md (WS2/WS3); ai-layer.md (WS4);
messaging.md (WS5); ADRs docs/adr/NNNN-<slug>.md. All diagrams are Mermaid (stateDiagram-v2, sequenceDiagram, flowchart) inside
markdown and must use the exact identifiers from the code after your change (state names, method names, event names).
ADR format (Nygard + options): Title, Status (Accepted | Proposed), Date (2026-10-20), Context, Decision, Options considered
(with why rejected), Consequences. One decision per ADR, max ~1 page. Status = Proposed for anything marked "confirm".

### Shared rules

- Contract = D1-D7 above. Anything it does not settle: a `// DECISION:` comment in code and a line in the report; never guess
  silently.
- Domain changes: smallest change; keep the existing tests green; add unit tests for every new rule/transition (Domain.Tests,
  xUnit, same style as the existing tests). Infrastructure tests: none. No new NuGet packages (if one seems necessary: STOP and
  report).
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files". Lead-only files:
  EfUnitOfWork.cs, TaskPilotDbContext.cs, Persistence/Conventions/*, *.csproj, Directory.*.props, packages.lock.json,
  migrations, db/init/*, docs/adr/README.md, docs/architecture/README.md.
- Commands that must pass in your worktree (from `src/`): `dotnet build TaskPilot.slnx -c Release` (0 warnings, never
  suppress), `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release`.
- Git: AGENTS.md rules (write every commit message with the `caveman-commit` skill; no agent attribution; no Co-Authored-By;
  use the configured git identity), commit on your branch only, never push, never merge.
- Report (final message + `docs/orchestration/architecture/ws<N>-report.md`, committed): Summary - Files - Decisions
  implemented (map to D-ids) - Tests added - Verification (each command, result) - DECISION items - Requests for changes
  outside owned files.
