# WS1 - Repository API: services, URL policy, controller actions (agent: Codex)

Task 3.5b of TaskPilot ("Git repository access: link a repository per project, read-only clone, bounded repository context for agents"). A member or administrator links one Git repository to a project from the project settings page; the Worker keeps a read-only local clone up to date; agents (3.6/3.7) ask `IRepositoryContextProvider` for a bounded context; nothing ever writes to the remote. Work in the worktree Orca gave you (branched from `feat/git-repositories`).

You implement the six repository operations end to end in the Api. ADR: 0106 (C1). You run after WS0 (merged into your base):
read its report `docs/orchestration/git-repositories/ws0-report.md` first.

## You OWN (exclusive)

- `src/TaskPilot.Domain.Impl/Projects/Repositories/**` EXCEPT `Sync/**` (WS2): application services for Get, Link, Update,
  Unlink, request Sync, list Branches (follow the existing Domain.Impl service pattern, Result types and the project access guard).
- `src/TaskPilot.Infrastructure.Impl/Git/RepositoryUrlPolicy.cs` (`IRepositoryUrlPolicy` over `GitOptions.AllowedHosts`:
  comma-separated, trimmed, case-insensitive exact host match; a trailing-dot host never matches by accident: normalise or refuse,
  record it) and its registration (Api AND Worker, C9: the Worker re-checks).
- The six actions in `src/TaskPilot.Api/Controllers/Projects/ProjectsController.cs` (WS0 added the two stubs), the request/response
  DTOs under `src/TaskPilot.Api/Contracts/Projects/**` and their mapping; the read query for the link + branch snapshot (a read
  store method in `src/TaskPilot.Infrastructure.Impl/Queries/**` if the pattern needs one; new file or the minimal method).
- The per-project limiter policy for Sync (C10) in the existing limiter registration, nothing else in that file.
- Your service registrations in the existing DI extension methods (the lead reconciles).
- Tests: `src/TaskPilot.Domain.Tests/Projects/Repositories/**` (not `Sync/`), controller/HTTP tests in `src/TaskPilot.Api.Tests/**`
  following the existing ones, URL policy tests with a configurable host list. ADR 0106,
  `docs/orchestration/git-repositories/ws1-report.md`.

NOT yours: domain types and ports (WS0, request changes), the clone store, the sync handler and the Worker (WS2), context provider
(WS3), `docs/api/**` (lead after WS0: request contract changes in your report), web (WS5).

## Work

1. **Link (G2, G3, G4, G8).** Access guard (404 when inaccessible, ADR 0033); domain syntax then `IRepositoryUrlPolicy` (400
   `Projects.RepositoryHostNotAllowed`); the token (if any) protected with the existing `ISecretProtector` BEFORE it reaches the
   domain; `MarkSyncQueued`; save; THEN publish `SyncRepository` through `IRepositorySyncDispatcher` (never inside
   SaveChangesAsync, messaging.md); 201 with Location. Archived project: link allowed (P-09). Second link: 409 per existing
   domain error.
2. **Update.** Keep/replace/clear credential (G3, WS0's type: omit = keep, explicit null/empty = clear); publish a sync only when
   URL, branch or credential changed (G4).
3. **Unlink.** Discard credential, publish the delete intent after commit, 204.
4. **Sync request (G4, G8).** 409 `Projects.Archived` on archived projects; when the status is already Queued or Syncing do not
   publish again and answer 202 with the current state (DECISION: idempotency rule, record it); else MarkSyncQueued, save, publish,
   202 + Location = GetProjectRepository. Rate limit (C10) 6 per minute per project -> 429.
5. **Get / Branches (G6, C7).** Response never contains a token or ciphertext (`hasCredentials` only); branches from the stored
   snapshot, default first then last commit date desc, `isDefault` computed; 409 `Projects.RepositoryNotSynced` before the first
   success; 404 when no link.
6. **Errors -> HTTP** through the existing problem-details mapping; add mappings for WS0's new errors.
7. **Tests (G12).** Every error branch of each service; credential protected before the domain (fake protector asserts it was
   called and the domain never saw the plaintext); publish happens after save (fake unit of work + dispatcher record the order);
   idempotent sync; archived; policy with configured hosts (match, case, not-listed, trailing dot, IP literal); HTTP tests for
   status codes, the no-token response, 429.

## Extra commands

Authorization parity and runtime-vs-contract parity tests green (66, no 501 left on the six repository operations).

## Lead notes after WS0 (win over the file lists above)

- The six repository actions live in `src/TaskPilot.Api/Controllers/Projects/ProjectRepositoryController.cs` (WS0 put the two new
  stubs there, next to the four existing ones): you own that file, not `ProjectsController.cs`. You also own the repository DTOs
  WS0 added (update `RepositoryLinkDto` / `RepositoryLinkRequest` as its report says: omitted `credentials` = keep, `null`/`""` =
  clear; a plain `string?` cannot tell them apart).
- Handle a publish that fails after the commit (WS0 report): otherwise the link stays `Queued` forever and the idempotency rule never
  publishes again. Record the failure (`MarkSyncStarted` + `RecordSyncFailed(NetworkError)` and save, or a documented equivalent).
- Move the six operation ids from `PendingProjectAccess` to `ProjectAccessCoverage` in `AuthorizationParityTests` and remove the 501
  attributes. The migration `RepositorySync` and `db/init/010-schema.sql` are already on your base (lead).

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
