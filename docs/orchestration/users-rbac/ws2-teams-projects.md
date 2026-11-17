# WS2 - Teams and projects (agent: Claude Code)

Task 3.2 of TaskPilot. Implement ListTeams, CreateTeam, GetTeam, AddTeamMember, RemoveTeamMember, CreateProject, GetProject,
ArchiveProject, UnarchiveProject, ListProjectAccess, GrantProjectAccess, RevokeProjectAccess, ListProjectMembers end to end. WS0
(merged into your base) wired the policies, the project access guard and the shared errors: read
`docs/orchestration/users-rbac/ws0-report.md` and use them (every ProjectAccess operation goes through the guard and is added to its
covered-operations list, so the parity test passes). WS1 (users) and WS3 (admin UI) run in parallel. Work in the worktree Orca gave
you (branched from the integrated `feat/users-rbac`); name your branch in the report.

## You OWN (exclusive, B3)

- `src/TaskPilot.Domain.Contracts/Identity/Teams/**`, `ITeamRepository` (+ EF), `Projects/**` (incl. `Project`, `ProjectErrors`,
  `IProjectRepository` + EF), new read ports for teams/projects in Domain.Contracts.
- `src/TaskPilot.Domain.Impl/Identity/Teams/**`, `src/TaskPilot.Domain.Impl/Projects/**` except WS0's guard files (add your operationIds
  to the guard's covered list - that one-line list edit is allowed), your registration lines (B5).
- `src/TaskPilot.Infrastructure.Impl/Queries/Team*`, `Project*` read stores (extend `ProjectReadStore` for GetProject / access / members;
  `ListProjects` output unchanged; reuse `ProjectVisibility`).
- Controllers: `Controllers/Projects/{ProjectsController (CreateProject, GetProject, Archive, Unarchive; ListProjects unchanged),
  ProjectAccessController, ProjectMembersController, TeamsController, TeamMembersController}` and their `Api/Contracts/Projects/*`
  mappings. NOT `ProjectRepositoryController` (stays 501, task 3.5).
- Tests: `src/TaskPilot.Domain.Tests/Identity/Teams/Commands|Queries/**`, `Domain.Tests/Projects/Commands|Queries/**` (reuse shared
  fakes, add local ones in your folders), Api.Tests new files for your mappings.
- ADRs 0076-0077 (optional). `docs/orchestration/users-rbac/ws2-report.md`.

NOT yours: Users/**, `IdentityErrors`, `IUserRepository` (WS1: if you need a user lookup, use the existing `IUserRepository.GetByIdAsync`
read-only; a new method is a Request), `web/`, `docs/api/**` (lead).

## Work (U1, U2, U3 visibility, U6, U7, U8, B12)

1. Teams: CreateTeam (name 1-100, unique case-insensitive -> 409 `Identity.TeamNameTaken`); ListTeams (admin: all; member: only their
   teams) and GetTeam (same rule, else 404 with the team not-found code, ADR 0033); AddTeamMember (user must exist -> 404
   `Identity.UserNotFound`; inactive users allowed, DECISION U6; duplicate -> 409 `Identity.MemberAlreadyInTeam`); RemoveTeamMember
   (not a member -> 404 `Identity.MemberNotInTeam`). Statuses exactly as the contract.
2. Projects: CreateProject (name 1-100, key `^[A-Z]{2,10}$`, unique -> 409 `Projects.KeyTaken`, description optional, no access at
   start; 201 + Location); GetProject (ProjectAccess through the guard; the contract's ProjectDto, derive only fields it has);
   Archive/Unarchive (Administrator; domain errors as they are); ListProjectAccess (ProjectAccess); Grant/Revoke (Administrator; team
   must exist -> 404; the domain's AccessAlreadyGranted / AccessNotFound); ListProjectMembers (ProjectAccess; users of the granted
   teams, deduplicated, active/inactive flagged, admins only if in a granted team).
3. Access changes take effect on the next request (per-request evaluation by the guard). An assignee who loses access keeps the
   assignment (no cascade, DECISION U6): add the known-limitation row to `docs/domain/rule-coverage.md` (you own the U6/U7 rows there).
4. Remove `501` from the ProducesResponseType of the 13 operations. Keep routes, names, parameters and statuses as in the contract.

## Acceptance

Backend commands pass; parity test green (your ProjectAccess operations moved from pending to covered); unit tests for every service
method: success + every error branch (404 incl. invisible team/project, 409, 400, archived where relevant).

## Autonomy (overrides every other instruction, including AGENTS.md and older briefs)

- Pablo (the user) is NOT available. Never ask him anything, never wait for a confirmation, never end with a question. Run your
  workstream to the end in one go. Do not use Orca `ask`: the lead will not answer design questions; decide.
- Wherever a protocol says "stop and ask": decide, write `// DECISION:` in code and a DECISION line in your report (what, why,
  alternative rejected), and continue. ADRs you write are `Accepted`.
- Hard safety limits, respected without asking: never push, never add remotes, never force anything, never rewrite history, never
  delete branches you did not create, never run `git clean`/`rm -rf` outside your own worktree, never touch Docker resources that do
  not belong to this compose project, never commit secrets, never add a NuGet or npm package (none is needed).
- Do not start, stop or rebuild the compose stack, the Api or the Worker unless this brief says so.
- If something cannot be done after reasonable effort, mark it NOT RUN / FAILED with the reason in your report and finish everything
  else. A partial, honest result beats a stalled run.

## Shared rules

- Contract = `docs/orchestration/users-rbac/contract.md` (U1-U12 and the lead amendments B1-B12; the amendments win). Read it fully
  first. Anything it does not settle: `// DECISION:` in code + a line in the report; never guess silently, never ask.
- Read before writing: `AGENTS.md`; `docs/architecture/auth.md` and `docs/architecture/README.md`; `docs/adr/README.md` and ADRs 0031,
  0033, 0037, 0046, 0049, 0050, 0053, 0056, 0066, 0069-0071; `docs/domain/domain-model.md`, `docs/domain/rule-coverage.md`;
  `docs/api/conventions.md`, `docs/api/modules/{identity,admin,projects}.yaml`, `docs/api/coverage.md`;
  `docs/orchestration/kanban-backend/status.md` (L3 write guard, L5, L6, L16, L17, R1); the code your scope touches.
- Smallest change; existing tests stay green, including the 3.1 unit tests and the whole Playwright suite (smoke, screens,
  api-kanban); read endpoints keep their output for unchanged data.
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files" in your report. Lead-only:
  `EfUnitOfWork.cs`, `TaskPilotDbContext.cs`, `Persistence/Conventions/*`, `*.csproj`, `Directory.*.props`, `packages.lock.json`,
  migrations, `db/init/*`, `docs/adr/README.md`, `docs/architecture/README.md`, `Program.cs` and DI registration files (`AddDomain`,
  `InfrastructureServiceCollectionExtensions`; WS0 may edit them; WS1/WS2 may add their own registration lines, B5),
  `web/package.json` + `package-lock.json`, `DemoDataSeeder`, `docs/api/**` and the JSON fixture after WS0 (request them, B6).
- Commands that must pass in your worktree: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress),
  `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release`; from `web/` `npm run lint`,
  `npm run typecheck`, `npm run build` (run `npm ci` first if `node_modules` is missing in your worktree).
- Git: AGENTS.md rules. Write every commit message with the globally installed `caveman-commit` skill; no agent attribution, no
  `Co-Authored-By` trailer; use the configured git identity. Commit on your worktree's branch only, never push. Small, logical commits.
- Report: your final message AND `docs/orchestration/users-rbac/ws<N>-report.md` (committed) with the sections Summary - Files -
  Decisions implemented (U-ids / B-ids) - Tests added (with counts) - Verification (each command, result) - DECISION items -
  Requests for changes outside owned files. Then report completion to Orca (`worker_done`) as your dispatch preamble describes.

## Lead note after WS0 (integrated at e7c8f43)

- WS0's "Guard API for WS1 / WS2" in `ws0-report.md` is binding: `TaskPilot.Domain.Projects.Access.ProjectAccessGuard`
  (`GetProjectAsync`, `GetTaskAsync`, `CanAccessAsync`, `CanUserAccessAsync`), `ProjectAccessCoverage.Operations`, and the
  `PendingProjectAccess` list in `Api.Tests/Auth/AuthorizationParityTests.cs` (WS2 may edit those two lists for its own operations).
- Administrator actions already carry `[Authorize(Policy = AuthPolicies.AdminOnly)]`: replace only the `NotImplementedYet()` bodies and
  keep the attributes (the parity test checks). `ListTeams`/`GetTeam` are Authenticated: team visibility is WS2's own rule.
- Codes: `IdentityErrors.UserNotFound`, `PasswordPolicy`, `CurrentPasswordIncorrect`; team not found is `AuthErrors.TeamNotFound`
  (code `Common.NotFound`, as projects.yaml says). `User.ChangeRole(newRole, activeAdminCount, now)` and
  `User.ChangePassword(newHash, now)` take `now` and revoke refresh tokens.
