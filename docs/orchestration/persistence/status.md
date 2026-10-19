# Persistence orchestration status

Lead: Claude Code on `feat/persistence`. Resume with `/orchestration <phase>`.

## Environment

| Item | State |
|---|---|
| Baseline | `dotnet build -c Release` 0 warnings; `dotnet test -c Release` 790 passed |
| Orca CLI | 1.4.229, runtime reachable |
| Codex | codex-cli 0.161.0 |
| Docker | **NOT installed** on this machine: WS5 and the final docker verification cannot be run (decision: proceed, report as NOT RUN) |
| Layout | backend-wide files live in `src/` (Directory.*.props, global.json, .config/dotnet-tools.json); repo root has `docker-compose.yml`, not `compose.yaml` (decision: extend `docker-compose.yml`) |

## Decisions taken with the user

- NuGet CVE: transitive pin of `System.Security.Cryptography.Pkcs` 10.0.13 (`CentralPackageTransitivePinningEnabled`); `Microsoft.Extensions.Configuration.Abstractions` / `DependencyInjection.Abstractions` bumped 10.0.12 -> 10.0.13 (EF 10.0.13 requires it).
- Docker missing: proceed, mark docker checks NOT RUN.
- Compose: extend existing `docker-compose.yml` with `sqlserver` + `db-init`; no `compose.yaml`.
- Commits: AGENTS.md rules (caveman-commit, no agent attribution) override the harness attribution reminder.

## Port inventory (the contract)

| Port | Methods today |
|---|---|
| `IUnitOfWork` | `SaveChangesAsync` |
| `IUserRepository` | GetByIdAsync, AddAsync, GetByEmailAsync, ExistsByEmailAsync, CountActiveAdminsAsync, GetByRefreshTokenHashAsync |
| `ITeamRepository` | GetByIdAsync, AddAsync, ExistsByNameAsync, GetTeamIdsForUserAsync |
| `IProjectRepository` | GetByIdAsync, AddAsync, ExistsByKeyAsync, GetAccessibleToTeamsAsync(teamIds) |
| `ITaskItemRepository` | GetByIdAsync, AddAsync, GetByProjectAsync(projectId, status?), GetByNumberAsync(projectId, number) |
| `IActivityEntryRepository` | AddAsync, GetByTaskAsync(taskItemId) |
| `IAiProviderConfigRepository` | GetAsync, AddAsync |
| `IRefinementRoundRepository` | GetByIdAsync, AddAsync, CountByTaskAsync, GetByTaskAsync |
| `IAgentRunRepository` | GetByIdAsync, AddAsync, GetActiveByTaskAsync |

Missing vs the brief (to be ADDED to the ports, each reported as a Domain change): `Update`, `Remove` (not User, Project, ActivityEntry, AiProviderConfig), `Save` (AiProviderConfig), users of a team, teams of a user (entities), projects accessible to a user, tasks ordered by Position, activity paging (skip/take, newest first), agent runs of a task, latest open refinement round.

No domain concurrency error exists, so `EfUnitOfWork` rethrows `DbUpdateConcurrencyException`.

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground | done |
| 2 | WS1 + schema gate | WS1 built; awaiting approval of `docs/db/schema.md` |
| 3 | Briefs + worktrees WS2-WS5 | pending |
| 4 | Integrate | pending |
| 5 | Migration + script | pending |
| 6 | Cross-review (max 3 cycles) | pending |
| 7 | Verification | pending |
