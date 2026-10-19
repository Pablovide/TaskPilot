# WS4 - Agents persistence (agent: Codex)

Branch `feat/persistence-ws4`. Goal: EF mapping + repositories for the Agents module (`AiProviderConfig`,
`RefinementRound`, `AgentRun`).

## You OWN (exclusive)

- `src/TaskPilot.Infrastructure/Persistence/Configurations/Agents/**`
- `src/TaskPilot.Infrastructure/Persistence/Repositories/Agents/**` (including `AgentsRepositoryRegistration.cs`)
- Domain ports only: `src/TaskPilot.Domain/Agents/Providers/IAiProviderConfigRepository.cs`,
  `src/TaskPilot.Domain/Agents/Refinement/IRefinementRoundRepository.cs`,
  `src/TaskPilot.Domain/Agents/Runs/IAgentRunRepository.cs`
- `docs/orchestration/persistence/ws4-report.md`

## You must NOT touch

Everything else, in particular `Configurations/Identity|Projects|Tasks`, `Repositories/Identity|Projects|Tasks`, the
lead-owned files listed in the shared context, `docs/db/`, compose/db files.

## Tables to map (exactly as in `docs/db/schema.md`)

agents: `AiProviderConfigs` (root, single row), `RefinementRounds` (root), `RefinementQuestions`, `AgentRuns` (root),
`StageExecutions`, `ChangeProposals`.

Specifics:
- `AiProviderConfig`: table `AiProviderConfigs`. Single-row: `HasCheckConstraint("CK_AiProviderConfigs_Singleton",
  "[Id] = 'a1b2c3d4-0000-4000-8000-000000000001'")` (the value of `AiProviderConfigId.Instance`; build the string from
  that constant, do not retype the GUID). `Kind` enum CHECK, `Model` nvarchar(200), `Endpoint` (`Uri?`) nvarchar(2048),
  optional complex `EncryptedSecret` -> column `ApiKeyCiphertext` nvarchar(4000), `MaxTokensPerRun` (CHECK `> 0`),
  `UpdatedBy` FK to `identity.Users` NO ACTION (no navigation), `UpdatedAt`.
- `RefinementRound`: `TaskItemId` FK to `tasks.TaskItems` NO ACTION (no navigation; `TaskItem` is mapped by WS3, stub it
  in your scratch check), `RoundNumber` (CHECK `>= 1`, unique `(TaskItemId, RoundNumber)`), `ProposedScore` (`Score`,
  `HasScoreCheck`), `ConfirmedScore` (`Score?`, `HasScoreCheck`), `Outcome` enum CHECK, `CreatedAt`, `EvaluatedAt`.
  `Questions` collection -> `RefinementQuestions` (cascade, `RefinementRoundId` required shadow FK, field access):
  `Text` nvarchar(2000), `QuestionCommentId` and `AnswerCommentId` (`CommentId`, the latter nullable) are FKs to
  `tasks.Comments` NO ACTION with NO navigation (`Comment` is mapped by WS3; stub it in your scratch check), each indexed,
  `AnsweredAt`.
- `AgentRun`: `TaskItemId` FK to `tasks.TaskItems` NO ACTION (no navigation), `Kind`/`Status`/`NextStage` enum CHECKs
  (`NextStage` is `PipelineStage?`), complex `TokenUsage` -> `TokensIn`/`TokensOut` (bigint, required), complex
  `RunLimits` -> `LimitsMaxReviewCycles`, `LimitsMaxTestCycles`, `LimitsMaxStageExecutions` (int), `TokenBudget`,
  `FailureReason` nvarchar(2000), `ReviewCycles`, `TestCycles`, `QueuedAt`/`StartedAt`/`FinishedAt`. The computed
  members `TotalStageExecutions` and `IsTerminal` are not mapped (read-only, no backing field: ignore explicitly if EF
  complains). Index `(TaskItemId, Status)`.
  `Stages` collection -> `StageExecutions` (cascade, `AgentRunId` required shadow FK, field access): `Stage`, `Outcome`
  enum CHECKs, `Cycle`, `Output` nvarchar(max), `Findings` (`ReviewFindingKinds` flags -> `HasEnumCheck` gives
  `BETWEEN 0 AND 7`), complex `TokenUsage` -> `TokensIn`/`TokensOut`, `At`.
  `Proposal` (`ChangeProposal`, reference navigation, 0..1) -> `ChangeProposals` (cascade, `AgentRunId` required shadow
  FK with a UNIQUE index): `Plan`, `DesignNotes`, `Patch`, `TestSummary` all nvarchar(max), `CreatedAt`.

## Repositories and queries

| Repository | Methods |
|---|---|
| `AiProviderConfigRepository` | existing: `GetAsync` (the single row), `AddAsync`. ADD to the port: `UpdateAsync`. **No Remove**. (The brief says "Get + Save only"; the port already models save as Add + tracked Update. Record that as a DECISION item.) |
| `RefinementRoundRepository` | existing: `GetByIdAsync` (with Questions), `AddAsync`, `CountByTaskAsync`, `GetByTaskAsync` (rounds of a task, ordered by RoundNumber). ADD: `UpdateAsync`, `RemoveAsync`, `GetLatestOpenByTaskAsync(TaskItemId)` -> `RefinementRound?` with `Outcome == Open`, highest `RoundNumber`, with Questions. |
| `AgentRunRepository` | existing: `GetByIdAsync` (with Stages + Proposal, `AsSplitQuery`), `AddAsync`, `GetActiveByTaskAsync` (Status Queued or Running). ADD: `UpdateAsync`, `RemoveAsync`, `GetByTaskAsync(TaskItemId)` -> all runs of a task (newest first by `QueuedAt`). |

Register the three repositories in `AgentsRepositoryRegistration`.

Trap to avoid: new children added to a tracked aggregate must be INSERTed, not UPDATEd; the lead's convention already
makes every key client-assigned (`ValueGeneratedNever`), so do not override it.

## Acceptance

All commands in the shared context pass; the scratch check shows DDL for these 6 tables matching schema.md and every
query translates with `ToQueryString()`. Report per the shared report format.

## Shared context (read fully; this brief stands alone)

TaskPilot is a .NET 10 monorepo (backend under `src/`, solution `src/TaskPilot.slnx`). The domain
(`src/TaskPilot.Domain`) is finished and has 790 passing unit tests. You are one of several parallel workstreams
building the SQL Server persistence layer in `src/TaskPilot.Infrastructure`. You work in your own git worktree on
branch `feat/persistence-ws<N>` created from `feat/persistence`. A lead orchestrator owns the integration branch.

Read first: `AGENTS.md`, `docs/domain/domain-model.md`, **`docs/db/schema.md` (the approved schema: the table, column,
type, index, FK and CHECK definitions there are your contract)**, `src/Directory.Build.props`
(`TreatWarningsAsErrors`, `AnalysisLevel latest-recommended`) and the domain types of your module.

### Already built by the lead (do not edit; use it)

All in `src/TaskPilot.Infrastructure/Persistence`:
- `TaskPilotDbContext` (sealed, no DbSet properties, use `Set<T>()`); it calls
  `ApplyConfigurationsFromAssembly`, so every `IEntityTypeConfiguration<T>` class you add is picked up automatically.
- `Conventions/` applied to the whole model: every strongly typed ID <-> `uniqueidentifier` (never configure
  converters per property); every domain enum <-> `tinyint`; `Score` <-> `tinyint`; every `DateTimeOffset` is
  `datetimeoffset(3)`; every aggregate root automatically gets shadow `Version` rowversion and its `DomainEvents` is
  ignored; every primary key is client-assigned (`ValueGeneratedNever`). **Do not repeat any of this.**
- Helpers in `EntityTypeBuilderExtensions` (call AFTER `ToTable`):
  - `HasActor(x => x.Prop, "Prefix", required: true|false)` maps an `Actor` to `<Prefix>Kind` + `<Prefix>UserId`, the
    FK to `identity.Users` (NO ACTION) and the `CK_<Table>_<Prefix>` check. Use it for every Actor property.
  - `HasEnumCheck<TEntity, TEnum>("Column")` adds the enum CHECK. Use it for every enum column.
  - `HasScoreCheck("Column")` adds the Score CHECK.
- `EfUnitOfWork` (`IUnitOfWork`), `InfrastructureServiceCollectionExtensions.AddInfrastructure`, and one registration
  hook per module: `Persistence/Repositories/<Module>/<Module>RepositoryRegistration.cs` exposing
  `Add<Module>Repositories(this IServiceCollection)` (currently an empty stub). **You register your repositories
  there** (scoped, port interface -> implementation) and nowhere else.

### Mapping rules (apply them; they come from the approved design)

- Folder layout: `Persistence/Configurations/<Module>/<Entity>Configuration.cs` (one `IEntityTypeConfiguration<T>`
  per entity, `internal sealed`), repositories in `Persistence/Repositories/<Module>/<Aggregate>Repository.cs`
  (`internal sealed`, constructor takes `TaskPilotDbContext`). Namespaces follow folders:
  `TaskPilot.Infrastructure.Persistence.Configurations.<Module>` / `...Repositories.<Module>`.
- Domain entities already have private parameterless constructors and private setters; map them with EF as is.
  Collections are `IReadOnlyList<T>` over private `_field` lists: configure the navigation with
  `UsePropertyAccessMode(PropertyAccessMode.Field)`.
- **Value objects are complex types** (`ComplexProperty`) inline in the owner table. EF does NOT map get-only
  properties of complex types by convention, so map EVERY property of every complex type explicitly
  (`c.Property(p => p.Value).HasColumnName("Email").HasMaxLength(254)`), otherwise model building throws
  "No suitable constructor was found". Optional VOs (`TokenUsage?`, `BlockReason?`, `BranchName?`,
  `EncryptedSecret?`) are optional complex properties (`IsRequired(false)`). Always set `HasColumnName` so columns are
  named exactly as in schema.md (not `Limits_MaxReviewCycles`).
- Child entities: own table, FK to the root as a **required shadow property** named `<Root>Id`
  (e.g. `HasOne<TaskItem>().WithMany(t => t.Comments).HasForeignKey("TaskItemId").IsRequired().OnDelete(DeleteBehavior.Cascade)`),
  cascade only from the aggregate root. Cross-aggregate references are plain FK columns
  (`HasOne<Other>().WithMany().HasForeignKey(...).OnDelete(DeleteBehavior.NoAction)`) with NO navigation properties.
- Index for every FK; the unique indexes and the extra indexes listed in schema.md; explicit
  `HasMaxLength` as in schema.md (never leave a string unbounded unless schema.md says `nvarchar(max)`).
- Table names are exactly those in schema.md (schema + plural PascalCase), PK column `Id`, columns PascalCase.
- Anything schema.md does not settle: add a `// DECISION:` comment and list it in your report. Never guess silently.

### Repository rules

- One repository per aggregate root implementing its existing port in `src/TaskPilot.Domain`.
- Basic CRUD per root: `GetByIdAsync` (loads the WHOLE aggregate with its children: `Include`/`AsSplitQuery`
  where it avoids cartesian explosion), `AddAsync`, `UpdateAsync` (attach/track), `RemoveAsync`. EXCEPT:
  `ActivityEntry` is append-only (Add + reads only); `User` and `Project` are never hard-deleted (no Remove);
  `AiProviderConfig` has Get + Add + Update only (it is a single row; no Remove). `TaskItem` hard delete is NOT
  implemented (report it as a DECISION item; the port does not declare it).
- Repositories never call `SaveChangesAsync` (the `IUnitOfWork` does). `AddAsync` only tracks.
- Reads returning aggregates are tracked; list queries feeding screens may use `AsNoTracking` but still return domain
  types (no DTOs).
- **Domain change rule.** Methods missing from a port but required by this brief MAY be added to the port interface in
  `src/TaskPilot.Domain`; that is the ONLY Domain change allowed and each one must be reported. You may edit only the
  `I*Repository.cs` files of YOUR module (named below). Constraints from `PortConventionTests` (must stay green):
  every port method returns a `Task`/`Task<T>` (so name them `UpdateAsync`/`RemoveAsync`, never `void`), every method
  takes a trailing `CancellationToken cancellationToken = default`, ports keep `GetByIdAsync` + `AddAsync`,
  `IAiProviderConfigRepository` has no `GetByIdAsync`, and `IActivityEntryRepository` may expose ONLY the two method
  names `AddAsync` and `GetByTaskAsync` (add skip/take as parameters of `GetByTaskAsync`).
- D1: if EF needs something the domain lacks, prefer EF features (backing fields, constructor binding) over changing the
  Domain. If a Domain change is unavoidable make the smallest one and report it.

### How to check your work without a database

Integration tests are out of scope. To prove model validity and query translation, use a THROWAWAY console project
OUTSIDE the repo (in your scratch/temp directory, never committed) that references
`src/TaskPilot.Infrastructure/TaskPilot.Infrastructure.csproj` and
`Microsoft.EntityFrameworkCore.SqlServer` 10.0.13 (set `<NuGetAudit>false</NuGetAudit>` there), builds
`new TaskPilotDbContext(new DbContextOptionsBuilder<TaskPilotDbContext>().UseSqlServer("Server=.;Database=x").Options)`
(the context is public), then (a) `context.GetService<IDesignTimeModel>().Model` to force model validation and
(b) generates DDL via `IMigrationsModelDiffer.GetDifferences(null, model.GetRelationalModel())` +
`IMigrationsSqlGenerator.Generate(...)` and compares it with `docs/db/schema.md`, and (c) calls `.ToQueryString()` on
each repository query (it never connects) to confirm it translates. Other workstreams' tables do not exist in your worktree, and `TaskPilotDbContext` is sealed, so for this check write
the scratch context yourself: a `DbContext` that calls `ConfigureConventions(b => b.ApplyTaskPilotConventions())`,
`modelBuilder.ApplyConfigurationsFromAssembly(typeof(TaskPilotDbContext).Assembly)`, and for every foreign entity your
tables point at (e.g. `Project`, `TaskItem`, `Comment`, `User`) a stub such as
`m.Entity<Project>(e => { e.ToTable("Projects", "projects"); e.Ignore(x => x.Name); /* ignore every other member */ })`
mapping only `Id`. Do not map other modules' tables in the repo.

### Global constraints

OUT OF SCOPE (do not add): application services, controllers, endpoints, DTOs, auth/JWT, password hashing, encryption
implementations, RabbitMQ, LLM clients, Git access; API/Worker/web containers in compose; domain-event dispatching
(the lead's `EfUnitOfWork` already clears events); integration tests of any kind (no infrastructure test project, no
Testcontainers, no test needing a database); **new tests of any kind**; migrations (the lead generates the single
`InitialCreate`); any NuGet package (if one seems needed, STOP and report it).

Do not edit: `TaskPilotDbContext.cs`, `Persistence/Conventions/*`, `EfUnitOfWork.cs`,
`InfrastructureServiceCollectionExtensions.cs`, `src/Directory.*.props`, `*.csproj`, `packages.lock.json`, `docs/db/`,
or any file owned by another workstream. If you need a change in a file you do not own, do not make it: list it under
"Requests for changes outside owned files" in your report.

Git: commit on your worktree branch only, conventional commits, message written with the `caveman-commit` skill, NEVER
mention an AI agent, no `Co-Authored-By` trailer, use the configured git identity, never push, never add a remote,
never touch other branches.

### Commands that must pass in YOUR worktree before you report (from the `src/` directory)

```
dotnet build TaskPilot.slnx -c Release          # zero warnings; never suppress a warning or relax Directory.Build.props
dotnet format TaskPilot.slnx --verify-no-changes
dotnet test TaskPilot.slnx -c Release           # the existing 790 domain tests stay green
```

Code style: file-scoped namespaces, one public/internal type per file, match the surrounding code's comment density
(few comments, `// DECISION:` where a choice is made), CRLF/LF as in the repo's `.editorconfig` (LF).

### Report format (final message, also saved to `docs/orchestration/persistence/ws<N>-report.md` and committed)

Summary - Files (each, why) - Tables/queries implemented - Verification (each command and its result) -
Domain changes (each port method added, why) - DECISION items - Requests for changes outside owned files.

When finished: if you were launched by the Orca orchestration protocol, follow the live preamble's instructions for
`worker_done`; otherwise stop and print the report.
