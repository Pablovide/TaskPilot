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
| 2 | WS1 + schema gate | done; schema.md approved by user |
| 3 | Briefs + worktrees WS2-WS5 | done (WS4 retried with Claude after Codex runner failure; WS5 Codex recovered) |
| 4 | Integrate | done: ws5, ws2, ws3, ws4 merged, build clean after each |
| 5 | Migration + script | done: InitialCreate + db/init/010-schema.sql (idempotent, applied twice on LocalDB) |
| 6 | Cross-review | cycle 1 done (5 findings: 3 fixed, 2 accepted); Codex reviewer never ran (runner failure), Claude fallback used |
| 7 | Verification | done except Docker (NOT RUN: Docker not installed) |

## Phase 3 launch (run_df87131c4e72)

| WS | Agent | Task | Dispatch | Worktree / branch |
|---|---|---|---|---|
| 2 | Claude Code | task_05b9291974a4 | ctx_10ba23ad019f | `~/orca/workspaces/TaskPilot/feat-persistence-ws2` / `Pablovide/feat-persistence-ws2` |
| 3 | Claude Code | task_becb2c2d8949 | ctx_361e5c232bd7 | `.../feat-persistence-ws3` / `Pablovide/feat-persistence-ws3` |
| 4 | Codex | task_f91ee15fe718 | ctx_f0e765ccab32 | `.../feat-persistence-ws4` / `Pablovide/feat-persistence-ws4` |
| 5 | Codex | task_4412c18c8df1 | ctx_d36bda9b3934 | `.../feat-persistence-ws5` / `Pablovide/feat-persistence-ws5` |

Deviation: Orca prefixes branch names with the git user (`Pablovide/feat-persistence-wsN`), not `feat/persistence-wsN`.
Base for all four: `feat/persistence` @ 2f51fd4. Next: merge one at a time (phase 4).

## Open items

- Orca dispatch `ctx_2c2db07861a5` (Codex read-only reviewer, worktree `feat/persistence-review1`) is `unverifiable`: not stopped without proof of exit.
- Docker verification NOT RUN. LocalDB (SQL Server) was used to apply `010-schema.sql` twice and to run a scratch end-to-end check of every repository (not committed).
