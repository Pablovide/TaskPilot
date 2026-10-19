# WS3 - Tasks persistence (agent: Claude Code)

Branch `feat/persistence-ws3`. Goal: EF mapping + repositories for the Tasks module (`TaskItem` aggregate and
`ActivityEntry`).

## You OWN (exclusive)

- `src/TaskPilot.Infrastructure/Persistence/Configurations/Tasks/**`
- `src/TaskPilot.Infrastructure/Persistence/Repositories/Tasks/**` (including `TasksRepositoryRegistration.cs`)
- Domain ports only: `src/TaskPilot.Domain/Tasks/TaskItems/ITaskItemRepository.cs`,
  `src/TaskPilot.Domain/Tasks/Activity/IActivityEntryRepository.cs`
- `docs/orchestration/persistence/ws3-report.md`

## You must NOT touch

Everything else, in particular `Configurations/Identity|Projects|Agents`, `Repositories/Identity|Projects|Agents`, the
lead-owned files listed in the shared context, `docs/db/`, compose/db files.

## Tables to map (exactly as in `docs/db/schema.md`)

tasks: `TaskItems` (root), `Comments`, `TaskLinks`, `Attachments`, `Reassignments`, `Checkpoints`, `TaskSummaries`,
`ActivityEntries` (root, append-only).

Specifics:
- `TaskItem`: `ProjectId` FK to `projects.Projects` NO ACTION (no navigation; `Project` is mapped by WS2, stub it in
  your scratch check). Complex `TaskNumber` -> column `Number` (unique index with `ProjectId`), `Title` nvarchar(200),
  `Description` nvarchar(max), `Reporter` = `HasActor(..., "Reporter")`, `Assignee` = `HasActor(..., "Assignee",
  required: false)`, `Score` property with `HasScoreCheck("Score")` (it is a `Score?`, the converter convention covers
  it), `WorkingBranch` optional complex `BranchName` (255), `Status` + `HasEnumCheck<TaskItem, TaskStatus>` (alias
  `using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;` because `System.Threading.Tasks.TaskStatus` clashes),
  `Position` `HasPrecision(28, 10)` (fractional ordering index), optional complex `BlockReason` -> columns
  `BlockedText` (nvarchar(1000)) + `BlockedAt` with a CHECK that both are NULL or both set. Indexes: unique
  `(ProjectId, Number)`, `(ProjectId, Status, Position)`, plus the indexes of every FK column (`ReporterUserId`,
  `AssigneeUserId` come from `HasActor`).
- Children (all cascade from `TaskItemId` required shadow FK, `UsePropertyAccessMode(Field)` on the collections
  `Comments`, `Attachments`, `Links`, `Reassignments`, `Checkpoints`, `Summaries`):
  - `Comments`: `Author` actor, `Body` nvarchar(max), `ReplyTo` (`CommentId?`) plain column, no FK, indexed.
  - `TaskLinks` (entity `TaskLink`; collection `TaskItem.Links`): the owning task is the required shadow FK named
    `SourceTaskId` (cascade); `TargetTaskId` is a second FK to `TaskItems` with NO ACTION and no navigation, indexed;
    unique index `(SourceTaskId, TargetTaskId, LinkType)`; `LinkType` enum CHECK.
  - `Attachments`: `FileName` 255, `ContentType` 255, `SizeBytes` (CHECK `> 0`), `StorageKey` 1024, `UploadedBy` FK to
    `identity.Users` NO ACTION (no navigation), indexed.
  - `Reassignments`: `From`, `To`, `By` all required actors (`HasActor` x3, prefixes `From`, `To`, `By`), `ContextNote`
    nvarchar(4000), `Instruction` nvarchar(4000) NULL, `Branch` complex `BranchName` (255, required).
  - `Checkpoints`: `Kind` enum CHECK, `Note` nvarchar(4000), `Author` actor.
  - `TaskSummaries`: `Author` actor, `Body` nvarchar(max), `Outcome` enum CHECK.
- `ActivityEntry`: `TaskItemId` FK to `TaskItems` NO ACTION (no navigation), `Actor` via `HasActor`, `Type` enum CHECK,
  `Data` nvarchar(max), optional complex `TokenUsage` -> columns `TokensIn`/`TokensOut` (bigint NULL) with a CHECK that
  both are NULL or both set, index `(TaskItemId, OccurredAt DESC)` (`IsDescending(false, true)`), it is a root so it
  has the automatic `Version`.
- `TaskItem` also holds other FKs to `identity.Users` for actors; only `HasActor` creates them.

## Repositories and queries

| Repository | Methods |
|---|---|
| `TaskItemRepository : ITaskItemRepository` | existing: `GetByIdAsync` (whole aggregate: all six child collections; use `AsSplitQuery`), `AddAsync`, `GetByProjectAsync(projectId, status?)` (**ordered by Position ascending**, tracked, includes children only if needed by callers; document the choice), `GetByNumberAsync(projectId, number)` (task by project + number, whole aggregate). ADD to the port: `UpdateAsync`. **No `RemoveAsync`** (D3: TaskItem hard delete is not implemented; report it as a DECISION item with your recommendation). |
| `ActivityEntryRepository : IActivityEntryRepository` | `AddAsync`; `GetByTaskAsync(taskItemId, skip, take, ct)` newest first (`OccurredAt` descending) paged. Change the port signature to `GetByTaskAsync(TaskItemId taskItemId, int skip = 0, int take = 50, CancellationToken cancellationToken = default)`: the port must still expose only the two method names `AddAsync` and `GetByTaskAsync`. List reads may be `AsNoTracking`. No Update/Remove. |

Trap to avoid: new children added to a tracked aggregate must be INSERTed, not UPDATEd; the lead's convention already
makes every key client-assigned (`ValueGeneratedNever`), so do not override it.

## Acceptance

All commands in the shared context pass; the scratch check shows DDL for these 8 tables matching schema.md and every
query translates with `ToQueryString()`. Register both repositories in `TasksRepositoryRegistration`. Report per the
shared report format.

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
