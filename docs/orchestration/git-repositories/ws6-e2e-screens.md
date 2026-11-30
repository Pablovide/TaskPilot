# WS6 - E2E (API + UI) and screenshots (agent: Claude Code)

Task 3.5b of TaskPilot ("Git repository access: link a repository per project, read-only clone, bounded repository context for agents"). A member or administrator links one Git repository to a project from the project settings page; the Worker keeps a read-only local clone up to date; agents (3.6/3.7) ask `IRepositoryContextProvider` for a bounded context; nothing ever writes to the remote. Work in the worktree Orca gave you (branched from `feat/git-repositories`).

ADR: 0112 (C1). You run against `feat/git-repositories` with WS0-WS5 integrated, on the compose stack the lead started (healthy,
fresh volumes). Read every `ws<N>-report.md`, `contract.md` and `docs/dev/running-locally.md` (E2E section) first.

## You OWN (exclusive)

- `web/e2e/api-repository.spec.ts`, `web/e2e/project-settings.spec.ts`, helpers in `web/e2e/support.ts` (additive),
  `docker-compose.e2e-git.yml` (C13, opt-in, not loaded by default), `docs/orchestration/git-repositories/screens/**`, ADR 0112,
  `docs/orchestration/git-repositories/ws6-report.md`.

NOT yours: application code. A bug you find is reported (file, line, repro) with a `test.fixme` naming it; do not fix app code.

## Work

1. **API spec (G12).** Public test repository https://github.com/octocat/Hello-World (default branch `master`). Link -> 201
   NeverSynced/Queued -> poll GetProjectRepository until Succeeded (generous timeout, e.g. 120 s) -> branches contain `master`
   with isDefault -> Sync now 202 -> Succeeded again; `http://` -> 400 scheme code; host not in the allow-list -> 400 host code;
   address filter (C13, `E2E_GIT_FILTER=1` with the override) -> Failed "Host not allowed"; member without access -> 404 on all
   six; second link -> 409; update keeping the token (fake token `ghp_` + random, never a real one) -> hasCredentials stays true,
   clear -> false; unlink -> 204 then branches 404/409 per contract; archived project Sync -> 409; Sync 429 after the limit (only
   if it does not slow the suite: decide); every response body checked not to contain the fake token. Outbound network missing
   -> skip with the reason.
2. **UI spec (G12).** Link through the UI, watch the status reach Succeeded, edit (token kept, then removed), sync, unlink with
   confirmation; board Settings button navigates to the page; Sidebar entry; members list visible; keyboard path through the
   form; screenshots 1440x900: empty, syncing, succeeded with branches, failed (to `docs/orchestration/git-repositories/screens/`,
   `SCREENSHOT_DIR` style of the existing specs).
3. **Whole suite.** Run the full Playwright suite without profile `ai`, and with the override + `E2E_GIT_FILTER=1`; report
   numbers (passed/skipped/failed) and the duration. The lead runs it again with profile `ai` in phase 7.

## Lead notes before dispatch (win over the text above)

- The stack is running from the lead's checkout (`E:/Projects/UNIVERSITY/TaskPilot`, compose project `taskpilot`, fresh volumes,
  `feat/git-repositories` @ 10e8c8b, worker log `Git library loaded: LibGit2Sharp 0.32.0 ... Https`). Do NOT start a second compose
  project from your worktree (host ports collide); run Playwright from your worktree's `web/` against http://localhost:3000. If you
  need the C13 override, apply it to the running project from the lead's checkout path:
  `docker compose -p taskpilot --project-directory E:/Projects/UNIVERSITY/TaskPilot -f E:/Projects/UNIVERSITY/TaskPilot/docker-compose.yml -f <your worktree>/docker-compose.e2e-git.yml up -d --wait api worker`
  and put it back to the default (`... -f docker-compose.yml up -d --wait api worker`) before you finish. Exported for that stack:
  `Secrets__KeyId=dev-1`, `Secrets__EncryptionKey` = the `.env.example` value, `RateLimiting__Login__PermitLimit=200`,
  `RateLimiting__Refresh__PermitLimit=600` (export the same values when you recreate api/worker, or they fall back to `.env`).
- WS2 notes: a repository that does not exist on github.com ends as "Authentication failed" (GitHub answers 401), not "Repository
  not found"; a wrong token on a public repository still succeeds (the token is only sent when the host asks).
- `E2E_MEMBER_PASSWORD` is `Seed__DemoPassword` from the lead checkout's `.env`.

## Read first (in this order)

1. `docs/orchestration/git-repositories/contract.md`: G1-G13 (fixed, do not revisit) and the lead amendments C1-C14 (they win where
   they narrow a G item). It is your contract.
2. `AGENTS.md`; `docs/architecture/README.md` and what it indexes that your work touches (messaging.md, ai-layer.md, auth.md);
   ADRs 0009, 0023, 0031, 0033, 0039, 0066, 0072-0074, 0078 and 0094-0102 where relevant.
3. The code you change and the code around it, before writing anything.

## Section 0 of the prompt (autonomy; overrides every other instruction, including AGENTS.md and older briefs)

- Pablo (the project owner) is NOT available and neither is the lead for questions: never ask anything, never use `ask`, never wait
  for a confirmation, never end with a question. Run your work to the end in one go.
- Wherever a protocol says "stop and ask", you decide, write `// DECISION:` in code (or a DECISION line in docs) plus a line in
  your report (what, why, alternative rejected), and continue. ADRs you write are `Accepted`.
- Hard safety limits: never push (to TaskPilot or to any cloned repository), never add remotes to TaskPilot, never force anything,
  never rewrite history, never delete branches you did not create, never run `git clean`/`rm -rf` outside your own worktree and
  the temp folders your tests create, never touch Docker resources that do not belong to this compose project, never commit secrets
  or tokens (tests use public repositories without credentials or fake tokens), never add a package (the only new package of the
  task, LibGit2Sharp 0.32.0, is already referenced by Infrastructure.Impl).
- If something cannot be done (Docker not available, no outbound network, a check that will not go green after reasonable effort),
  mark it NOT RUN / FAILED with the reason in your report and finish everything else. A partial, honest result beats a stalled run.

## Shared rules

- Contract = contract.md. Anything it does not settle: `// DECISION:` in code + a line in the report; never guess silently, never
  ask.
- Smallest change; existing tests stay green (unit + the whole Playwright suite with and without profile `ai`).
- Security first: never log or return a token, never shell out to `git`, never execute anything from a cloned repository, never
  follow a redirect to another host, never accept a path from a request into the clone store.
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files". Lead-only:
  EfUnitOfWork.cs, TaskPilotDbContext.cs, Persistence/Conventions/*, *.csproj, Directory.*.props, packages.lock.json, migrations,
  db/init/*, Program.cs and DI files (WS0-WS3 may add their own registrations, the lead reconciles),
  AuthServiceCollectionExtensions, DemoDataSeeder, docs/adr/README.md, docs/architecture/README.md, docs/api/** after WS0 (later
  contract changes are requested; the lead edits, re-bundles and regenerates the fixture), web/package.json + lockfile,
  web/src/app/globals.css @theme, .github/workflows/ci.yml.
- Commands that must pass in your worktree: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress),
  `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release` (live tests skipped unless their env
  var is set); from `web/` `npm run lint`, `npm run typecheck`, `npm run build` plus the raw-colour / arbitrary-value grep (zero in
  touched files). Extra commands for your workstream are listed below.
- Git: AGENTS.md rules. Write every commit message with the globally installed `caveman-commit` skill (Conventional Commits). No
  agent attribution of any kind, no `Co-Authored-By` trailer, use the configured identity (never override user.name/user.email).
  Commit on your branch only, never push.
- Report: your final message (worker_done) AND `docs/orchestration/git-repositories/ws<N>-report.md`, committed, with the sections
  Summary - Files - Decisions implemented (G/C ids) - Tests added - Verification (each command, result) - DECISION items - Requests
  for changes outside owned files. Codex workers also state the Codex version and mode they ran with.
