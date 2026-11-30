# WS4 - Compose, worker image, configuration and docs (agent: Codex)

Task 3.5b of TaskPilot ("Git repository access: link a repository per project, read-only clone, bounded repository context for agents"). A member or administrator links one Git repository to a project from the project settings page; the Worker keeps a read-only local clone up to date; agents (3.6/3.7) ask `IRepositoryContextProvider` for a bounded context; nothing ever writes to the remote. Work in the worktree Orca gave you (branched from `feat/git-repositories`).

ADR: 0110 (C1). Read `ws0-report.md` first. No C#.

## You OWN (exclusive)

- `docker-compose.yml` (named volume `repos` mounted only in the worker at the `Git__ClonesRoot` path; `Git__*` variables passed to
  api and worker as the compose file does for other keys), `src/TaskPilot.Worker/Dockerfile` (create the mount point owned by the
  non-root `$APP_UID` user before `USER`, so a fresh named volume inherits the ownership), `.env.example` (`Git__AllowedHosts`
  default `github.com,gitlab.com,bitbucket.org`, `Git__ClonesRoot` `/var/lib/taskpilot/repos`, `Git__SyncTimeoutSeconds` 300,
  `Git__MaxRepositorySizeMB` 500, with comments), `docs/dev/running-locally.md` (link a repository, add a host to the allow-list,
  wipe the clones volume, why self-hosted Git on localhost/private addresses is refused by design),
  `docs/architecture/messaging.md` (the `repository-sync` queue, DLQ, message types per WS0's ADR), new
  `docs/architecture/git.md` (flow link -> message -> worker -> clone -> snapshot -> context; security model: https + allow-list,
  address filter, credentials, read-only, no hooks/checkout, limits; multi-instance limitation; what 3.6 calls).
- ADR 0110, `docs/orchestration/git-repositories/ws4-report.md`.

NOT yours: any C#, `docs/architecture/README.md` and `overview.md` (lead: request the index row), `docs/api/**`, web.

## Work

1. Compose, Dockerfile and `.env.example` as above. Keep the user's existing `.env` untouched (never edit it); compose must still
   start with an `.env` that lacks the new keys (defaults via `${Git__AllowedHosts:-github.com,gitlab.com,bitbucket.org}` or the
   existing style).
2. Native library in the real worker image (G10, C4): build it, then prove in a one-off container from that image that
   `/app/runtimes/linux-x64/native/libgit2-*.so` exists and `ldd` reports no missing library (the runtime image has no SDK, so this
   is the check; a log line from WS2's self-check comes later). If a library is missing, install it in the runtime stage and record
   it.
3. Docs as listed, accurate to WS0's ADRs and contract.md; describe the image as Ubuntu 24.04 (C4).

## Extra commands

`docker compose config` (also with `--profile ai`); `docker compose up --build -d worker` with its dependencies until healthy,
`docker compose ps`, then `docker compose down` (no `-v`: other volumes hold data). The Docker daemon is running on this machine.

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
