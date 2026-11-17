# WS4 - E2E and login fixture (agent: Claude Code)

Task 3.2 of TaskPilot. Write the API and UI end-to-end tests of U11 and the login hardening of U9, against the RUNNING compose stack
of the integrated branch (the lead started it with `docker compose up --build -d --wait`; web http://localhost:3000, api
http://localhost:8080). Do not start, stop or rebuild the stack yourself, EXCEPT once if your rate-limit passthrough (step 1) must be
verified: then ask nothing, run `docker compose up -d --wait api` with the variable exported, and say so in the report. Read the
existing `web/e2e/*.ts`, `web/playwright.config.ts`, `.github/workflows/ci.yml`, `docs/dev/running-locally.md`, ADRs 0063-0065, and
the ws0-ws3 reports of this task. Work in the worktree Orca gave you; name your branch in the report. The repo `.env` lives in the main
checkout `E:\Projects\UNIVERSITY\TaskPilot\.env`; read credentials the way `web/e2e/support.ts` does (env with documented defaults).

## You OWN (exclusive)

- `web/e2e/api-admin.spec.ts`, `web/e2e/admin.spec.ts`, a Playwright global setup (+ the `globalSetup`/storage-state lines in
  `web/playwright.config.ts`), helpers in `web/e2e/support.ts` (do not break the existing specs: smoke, screens, api-kanban must
  still pass; move them onto the shared logins where that removes repeated logins).
- U9/B7: `docker-compose.yml` `api.environment` passthrough `RateLimiting__Login__PermitLimit: ${RateLimiting__Login__PermitLimit:-10}`
  (default unchanged), the CI `e2e` job env setting it high (e.g. 200) for the compose run only, and the local e2e instructions in
  `docs/dev/running-locally.md`.
- `docs/orchestration/users-rbac/screens/**` (screenshots 1440x900: Users, Teams, Projects tabs and the change-password dialog).
- ADR 0079 (optional: e2e login fixture + rate-limit setting). `docs/orchestration/users-rbac/ws4-report.md`.

NOT yours: `src/**`, `web/src/**` (report UI bugs, do not fix them), `.env.example` (stays production-like).

## Scenarios (U11; every test creates its own data with unique names; never depend on other tests' data or order)

API (`api-admin.spec.ts`): admin creates a user -> user logs in -> member (ada) calls an admin operation -> 403 `Auth.AdminRequired`;
admin creates a team, adds the user, creates a project, grants the team -> the user sees the project in ListProjects and its board;
revoke -> 404 on the board on the next request; change role to Admin -> after refresh the new access token has admin rights; refresh
with a token issued before a role change or a password change -> 401; deactivate -> refresh 401 and login 401; LastAdmin -> 409 (use a
scenario that cannot lock the suite out: e.g. demote the seeded admin while it is the only active admin only if you can restore it;
otherwise create the situation with your own data - DECISION); ChangeMyPassword wrong current -> 400 `Identity.CurrentPasswordIncorrect`,
right -> 204 and the old refresh cookie no longer works (do this on a user you created, never on a seeded one); duplicate email, team
name and project key -> 409. Every problem is `application/problem+json` with `code`.
UI (`admin.spec.ts`): admin creates a user, a team, a project and grants access through the UI; the member then sees the project; a
member cannot open `/admin` (and has no sidebar entry); screenshots.

If the running API or UI disagrees with the contract, assert the contract and report the failure (do not weaken assertions).

## Acceptance

From `web/`: `npm run lint`, `npm run typecheck` pass; `npx playwright test` (whole suite) passes against the stack, run TWICE in a row
without restarting the Api (proves the login fixture keeps the suite under the default limit or the e2e limit); paste both summaries.
CI YAML parses. Backend commands not needed (no `src/` change).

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
