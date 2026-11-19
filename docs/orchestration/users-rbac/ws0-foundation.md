# WS0 - Foundation: RBAC policies, project access guard, token revocation (agent: Claude Code)

Task 3.2 of TaskPilot. You build what WS1 (users + ChangeMyPassword), WS2 (teams + projects) and WS3 (admin UI) need so they can run in
parallel after you. You do NOT implement the 21 operations themselves (they stay 501 until WS1/WS2), but you wire their
authorization now. Work in the worktree Orca gave you (branched from `feat/users-rbac`); name your branch in the report.

## You OWN (exclusive)

- `src/TaskPilot.Domain.Impl/Projects/Access/**` (or the folder you choose) - the generalised project access guard (U3, B4) - and the
  migration of `Domain.Impl/Tasks/Commands/TaskWriteGuard` (+ the 3.1 task/comment services if needed) and the existing read services
  (`TaskQueries`, `BoardQueries`, `ProjectQueries`) onto it where a per-project check applies.
- `src/TaskPilot.Domain.Contracts/Identity/Users/User.cs` (U4: `ChangeRole(newRole, activeAdminCount, now)` revokes all refresh
  tokens when the role really changes; `ChangePassword(newHash, now)` revokes all refresh tokens), `IdentityErrors.cs` additions of B3,
  `IProjectAccessService` if the guard needs a new port method (+ `Infrastructure.Impl/Identity/ProjectAccessService.cs`).
- Api authorization: `src/TaskPilot.Api/Auth/**` (policy, `ProblemAuthorizationResultHandler` keeps answering 403
  `Auth.AdminRequired`, B1), and the `[Authorize(Policy = AuthPolicies.AdminOnly)]` / `[AllowAnonymous]` ATTRIBUTES on every controller
  action whose `x-authz` requires it (actions stay 501 where WS1/WS2 implement them later; you only touch attributes and usings in
  those controllers).
- The authorization parity test in `src/TaskPilot.Api.Tests/Auth/` (U3): read `Fixtures/openapi.bundled.json` (the lead generated it
  and the csproj copies it to the output), map every operationId to its controller action by route `Name`, assert 64/64 matched and
  that each action's effective level (action + controller attributes, `AllowAnonymous` wins) equals `x-authz`; ProjectAccess actions
  must be in the guard's covered-operations list (B4) - list there only operations whose service really goes through the guard; for
  ProjectAccess operations still 501 (implemented by later tasks, e.g. links, attachments, agents, repository) keep an explicit
  "pending" list in the test with the owning task, so a newly implemented one must move to the covered list.
- Tests: `src/TaskPilot.Domain.Tests/Identity/Users/**` (U4), `src/TaskPilot.Domain.Tests/Projects/Access/**` (guard: admin, member
  with a granted team, member without, missing project, archived handling stays where 3.1 had it), `src/TaskPilot.Api.Tests/Auth/**`,
  updates to existing tests your changes break (e.g. callers of `ChangeRole`/`ChangePassword`: `AuthService`, seeder, fakes).
- Docs: `docs/architecture/auth.md` "Authorization" section (U12: levels, guard, parity test, 404 vs 403, revocation rules, residual
  15-minute risk), `docs/domain/rule-coverage.md` U4 rows, `docs/api/**` only for contract edits U3/U4 need (re-bundle YAML and JSON
  fixture, redocly lint 0/0), ADRs 0072 (authorization levels + parity test), 0073 (refresh-token revocation on role/password change +
  accepted residual risk), 0074 (project access guard generalisation).
- DI files and `Program.cs` if the guard needs registration.
- `docs/orchestration/users-rbac/ws0-report.md`.

## Work

1. Guard (U3, B4): one Domain.Impl component every ProjectAccess service uses (admin -> always; member -> one of their teams is granted
   on the project; missing or inaccessible -> the resource's not-found result). Rewire 3.1's `TaskWriteGuard` on it without changing
   any 3.1 behaviour (all 3.1 unit tests stay green unchanged unless a test only exercised moved plumbing). Keep `ProjectVisibility`
   for SQL list filters and pin guard vs visibility to the same truth table in a test where feasible.
2. U4 domain changes + tests (role unchanged -> no revocation; role changed -> all active tokens revoked; LastAdmin still refused;
   password change revokes; Deactivate keeps revoking; `AuthService.RefreshAsync` still refuses inactive users - add a test if missing).
3. Errors of B3 in `IdentityErrors` with codes matching the contract; each with a test and a conventions row (U8).
4. Policies on every controller per `x-authz` (17 Administrator, 3 Anonymous, the rest neither). A member calling an Administrator
   action answers 403 problem+json `Auth.AdminRequired` (already the handler's behaviour; add an Api.Tests test of the handler output).
5. Parity test (U3) with clear failure messages listing mismatches.
6. Docs + ADRs as listed. Report the exact guard API (namespaces, signatures, how to add an operationId to the covered list) for the
   WS1/WS2 briefs.

## Acceptance

Backend commands pass (0 warnings, format clean, every existing test green); web commands untouched but still pass; parity test
covers 64/64 operations; redocly lint 0/0 and fixture regenerated if the contract changed.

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
