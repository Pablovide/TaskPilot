# WS1 - Users and me (agent: Claude Code)

Task 3.2 of TaskPilot. Implement CreateUser, ListUsers, GetUser, ChangeUserRole, DeactivateUser, ReactivateUser (Administrator) and
ChangeMyPassword (Authenticated) end to end. WS0 (merged into your base) wired the policies, the guard, the U4 domain changes and the
shared errors: read `docs/orchestration/users-rbac/ws0-report.md` and use them. WS2 (teams/projects) and WS3 (admin UI) run in
parallel. Work in the worktree Orca gave you (branched from the integrated `feat/users-rbac`); name your branch in the report.

## You OWN (exclusive, B3)

- `src/TaskPilot.Domain.Contracts/Identity/Users/**`, `IdentityErrors.cs`, `IUserRepository` (+ `Infrastructure.Impl` user repository),
  new read port(s) for users in Domain.Contracts (e.g. `Identity/Queries/IUserReadStore`).
- `src/TaskPilot.Domain.Impl/Identity/Users/**` (e.g. `UserCommands`, `UserQueries`; ChangeMyPassword may live there or next to
  `AuthService` - DECISION), your registration lines (B5).
- `src/TaskPilot.Infrastructure.Impl/Queries/User*` read store (+ its registration line).
- `src/TaskPilot.Api/Controllers/Admin/UsersController.cs`, the `ChangeMyPassword` action in `Controllers/Identity/MeController.cs`
  (GetMe unchanged), `Api/Contracts/Admin/*` and `Api/Contracts/Identity/*` mappings for these operations, the cookie clearing helper
  use (reuse `RefreshCookie`).
- Tests: `src/TaskPilot.Domain.Tests/Identity/Users/Commands|Queries/**` (your service tests; reuse the 3.1 fakes in
  `Tasks/Commands/Fakes` and `Identity/Auth/AuthFakes.cs` - extend with local fakes in your folder if a knob is missing, never edit the
  shared ones), `src/TaskPilot.Api.Tests/` new files for the cookie clearing and your error mappings.
- ADR 0075 (optional). `docs/orchestration/users-rbac/ws1-report.md`.

NOT yours: Teams/**, Projects/**, `ProjectErrors`, `ITeamRepository`, `IProjectRepository` (WS2), `web/` (WS3), `docs/api/**` (lead).

## Work (U1, U2, U4, U5, U8, B1, B10, B12)

1. CreateUser: email valid + unique case-insensitive (409 `Identity.EmailTaken`), display name 1-100, password 12-128 (400
   `Identity.PasswordPolicy`), role, hashed with `IPasswordHasher`, creator = current admin (`User.Create`). 201 + Location + UserDto.
2. ListUsers: cursor-paged per the contract (limit/cursor; same opaque-cursor style as `TaskQueries`), ordered by display name then id;
   filters only if the contract defines them. GetUser: 404 `Identity.UserNotFound`, includes the user's teams (if UserDto lacks the
   field, request the contract change from the lead in your report and implement it behind the DTO only once the lead confirms -
   otherwise do not invent the field, U7/D2).
3. ChangeUserRole / DeactivateUser / ReactivateUser: active-admin count from the repository, `LastAdmin` -> 409; self-demotion and
   self-deactivation allowed unless LastAdmin (B10); the U4 revocation is the domain's. Already active/inactive -> the domain's 409.
4. ChangeMyPassword: verify current (400 `Identity.CurrentPasswordIncorrect`), policy (400 `Identity.PasswordPolicy`),
   `ChangePassword(newHash, now)` (revokes every session), 204 and clear `tp_refresh` (same attributes as `RefreshCookie` sets).
5. Remove `501` from the ProducesResponseType of the 7 operations. Keep routes, names, parameters and statuses as in the contract.

## Acceptance

Backend commands pass; web untouched. Unit tests for every service method: success + every error branch (404, 409, 400 validation,
LastAdmin, self-demotion allowed, revocation observed through the fakes), Api.Tests for the cookie clearing.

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
