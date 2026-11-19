# WS3 - Admin UI (agent: Claude Code)

Task 3.2 of TaskPilot. Build the minimal admin UI of U10 in `web/`, against the API contract in `docs/api/**` (the operations are being
implemented in parallel by WS1/WS2; do not mock them, B8). WS0 (merged into your base) wired the policies. Work in the worktree Orca
gave you (branched from the integrated `feat/users-rbac`); name your branch in the report. Load the `figma:figma-design-to-code`
skill before any Figma call; Figma file `FdNbFTbitQzgb2yh0j5qzQ`, screen "06 Project settings" (find the node with `get_metadata`) is
a layout reference only; if the Figma MCP is unavailable, skip it.

## You OWN (exclusive)

- `web/src/app/(app)/admin/**`, `web/src/components/admin/**` (new primitives: table, dialog, select, confirmation, with tokens only),
  the change-password item in `web/src/components/shell/UserMenu.tsx`, the "Admin" label/visibility in
  `web/src/components/shell/Sidebar.tsx`, the "New project" button on `web/src/app/(app)/projects/page.tsx`, the `/login` notice for
  "Password changed, sign in again" in `web/src/app/login/page.tsx` (notice only), `web/src/lib/api/**` additions (users, teams,
  projects, me: typed with the contract's schema names and fields, TanStack Query hooks + mutations invalidating affected lists).
- `docs/design/components.md` rows ("code-only, not in Figma"), ADR 0078 (code-only admin UI built from the design system).
- `docs/orchestration/users-rbac/ws3-report.md`.

NOT yours: anything under `src/`, `web/e2e/**` (WS4), `web/package.json`/lock, the other app pages.

## Work (U10, B8, B10)

1. `/admin` page: admins only (members: the app's 404/forbidden state; the Sidebar entry is hidden for members); Tabs Users, Teams,
   Projects, AI provider (Disabled, accessible description "Available in a later iteration"). Rename the sidebar entry to "Admin".
2. Users tab, Teams tab, Projects tab, change-password dialog and the Projects page "New project" button exactly as U10 describes
   (confirmation step for deactivate and for demoting an admin; the self-demotion warning of B10).
3. Errors: problem+json `errors[field]` inline next to the field, otherwise `detail`/`title` as a form-level message; 403 `Auth.AdminRequired`
   handled as "not allowed". After ChangeMyPassword 204: sign out locally and go to `/login?notice=password-changed` (or equivalent).
4. Design: tokens from `docs/ui-design-system.md` only (no raw colours, no arbitrary Tailwind values), existing `components/ui`,
   `PageHeader`; accessibility per 2.7 D7 (labels, visible focus, keyboard tabs, Escape closes dialogs and returns focus).
5. Keep existing pages unchanged otherwise; smoke/screens e2e selectors must keep working (do not rename visible texts they use:
   check `web/e2e/*.ts`).

## Acceptance

From `web/`: `npm run lint`, `npm run typecheck`, `npm run build` pass; `grep` shows no raw hex/rgb colours and no arbitrary `[...]`
Tailwind values in your files; backend untouched. The report lists the API calls each screen makes (operationId) so WS4 can test them.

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
