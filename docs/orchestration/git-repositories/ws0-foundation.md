# WS0 - Foundation: domain, ports, messaging contract, API contract (agent: Claude Code)

Task 3.5b of TaskPilot ("Git repository access: link a repository per project, read-only clone, bounded repository context for agents"). A member or administrator links one Git repository to a project from the project settings page; the Worker keeps a read-only local clone up to date; agents (3.6/3.7) ask `IRepositoryContextProvider` for a bounded context; nothing ever writes to the remote. Work in the worktree Orca gave you (branched from `feat/git-repositories`).

You build what WS1 (repository API), WS2 (Worker sync + clone store), WS3 (context provider), WS4 (compose + docs) and WS5
(settings page) consume in parallel right after you. You build no application service, no clone store, no context adapter and no
screen. ADRs: 0103-0105 (C1).

## You OWN (exclusive)

- `src/TaskPilot.Domain.Contracts/Projects/**` (RepositoryUrl, RepositoryLink, Project repository commands, ProjectErrors, new sync
  state types, the branch snapshot value type, `IRepositoryUrlPolicy`, `IRepositoryCloneStore` and its target/outcome/failure types,
  C8), `src/TaskPilot.Domain.Contracts/Agents/Llm/` (reshaped `IRepositoryContextProvider`, `RepositoryContextRequest`,
  `RepositoryContextResult`, `ITokenEstimator` + implementation, C6), `src/TaskPilot.Domain.Contracts/Common/Messaging/` (the
  `SyncRepository` / `DeleteRepositoryClone` contracts, queue and routing names, `IRepositorySyncDispatcher`).
- `src/TaskPilot.Infrastructure.Impl/Git/GitOptions.cs` and `src/TaskPilot.Infrastructure.Impl/Git/IRepositoryCloneLocator.cs`
  (internal seam, C8), the RabbitMQ publisher of `IRepositorySyncDispatcher` and the `repository-sync` queue + DLQ declaration in
  `src/TaskPilot.Infrastructure.Impl/Messaging/**` (follow `RabbitMqAgentRunDispatcher` and the existing topology exactly; register
  it in the messaging DI extension so the Api and Worker hosts resolve it).
- EF configuration of RepositoryLink and the new `RepositoryBranches` table (C7) under
  `src/TaskPilot.Infrastructure.Impl/Persistence/Configurations/Projects/**` (the lead writes the migration and regenerates
  `db/init/010-schema.sql` after you).
- `src/TaskPilot.Api/Controllers/Projects/ProjectsController.cs`: ONLY add the two new actions `SyncProjectRepository` and
  `ListProjectRepositoryBranches` returning 501 like the four existing repository actions, with the same attributes/guard
  pattern, so contract parity holds at 66 operations. WS1 implements all six afterwards.
- Every caller you break (for example `RecordSync`, `RepositoryContextRequest.Create`): fix it minimally.
- Tests: `src/TaskPilot.Domain.Tests/**` for all of the above; the dependency-convention test (no Domain project references
  LibGit2Sharp, G13); `src/TaskPilot.Api.Tests/Auth/AuthorizationParityTests.cs` and the runtime-vs-contract parity test (64 -> 66).
- `docs/api/**` (projects.yaml paths and schemas, conventions.md error table, dist bundle), `docs/api/coverage.md` (operation
  count 66 and the two new rows; leave the implementation-status flip for the four existing operations to the lead),
  `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`, `docs/domain/domain-model.md`, `docs/db/schema.md` (RepositoryLinks
  columns, RepositoryBranches), ADR 0009 consequences amendment (G9), ADRs 0103-0105,
  `docs/orchestration/git-repositories/ws0-report.md`.

NOT yours: Domain.Impl services (WS1, WS2), `Infrastructure.Impl/Git/**` other than your two files (WS1 policy, WS2 store,
WS3 context), the Worker (WS2), compose/.env/docs architecture (WS4), `web/**` (WS5), migrations and `db/init/*` (lead).

## Work

1. **RepositoryUrl (G2).** https only; `http`, `ssh`, `git` and scp-like `git@host:path` refused with
   `Projects.RepositoryUrlSchemeNotAllowed`; refuse user-info, query and fragment (existing or new invalid-URL error, decide and
   record). Trailing-dot and IP-literal hosts: the syntax stays the domain's job, the allow-list is the policy's (G2). Update
   `RepositoryUrlTests` and every builder using an ssh/http URL.
2. **Credential keep/clear (G3).** `Project.UpdateRepositoryLink` gains an explicit keep/replace/clear option (a small type, not a
   bool + nullable pair). Unit tests for keep, replace, clear. Unlink discards the credential (existing behaviour, test it).
3. **Sync state (G4, C7).** `SyncStatus` enum (NeverSynced, Queued, Syncing, Succeeded, Failed), `LastSyncError` (one of the fixed
   messages, max 500), `HeadCommit` (40-hex sha), `RepositorySizeBytes`, the branch snapshot (C7: name, head sha, last commit date;
   cap 500). Commands `MarkSyncQueued(linkId)`, `MarkSyncStarted(linkId)`, `RecordSyncSucceeded(linkId, head, size, branches,
   now)` (replaces `RecordSync`), `RecordSyncFailed(linkId, reason, now)`; each is a no-op returning success-without-change (or a
   typed "stale" result, decide) when the link id is not the current link; state-transition tests including stale no-ops.
   Decide whether Update (URL/branch/credential changed) resets HeadCommit/branches (the clone is recreated, C12) and record it.
   Errors: `Projects.RepositoryUrlSchemeNotAllowed`, `Projects.RepositoryHostNotAllowed`, `Projects.RepositoryNotSynced`,
   `Projects.BranchNotFound` (if missing), one unit test each.
4. **Fixed sync failure messages (G4).** One constants class with the exact sanitized strings ("Host not allowed.",
   "Authentication failed.", "Repository not found.", "Default branch not found.", "Timed out.", "Repository too large.",
   "Network error." or your final wording) and the `RepositorySyncFailure` enum mapped to them; listed in projects.yaml.
5. **Ports (C6, C8).** As C8 says. `RepositoryContextRequest.Create(projectId, branch, query, tokenBudget, pathHints)` validates
   (query non-empty, budget > 0 and a sane max, hints relative paths without `..`); result `(Context, TokensUsed, Commit, Files,
   Omitted)`. `ITokenEstimator` + `CharacterTokenEstimator` (ceil(chars / 4)).
6. **Messaging (G4, G5 architect's call).** `SyncRepository { projectId, linkId, requestedAt }` and the delete intent; queue
   `repository-sync` + its DLQ in the existing exchange topology; the publisher; ADR on the choice (one queue with a type header
   vs a single message with an intent). Prefetch 1 and manual ack are the consumer's (WS2) but declare the queue arguments
   (DLX) here so both hosts agree.
7. **EF (C7).** RepositoryLink new columns, RepositoryBranches table (FK cascade, unique (RepositoryLinkId, Name), name max length
   = BranchName max), mapping of the snapshot collection. Build must stay green; the lead adds the migration.
8. **Contract (G1, G8, G9).** projects.yaml: real responses for the four operations (remove 501), the two new operations (Sync:
   202 + Location, 404, 409 `Projects.Archived`, 429; Branches: 200, 404, 409 `Projects.RepositoryNotSynced`), RepositoryLink
   schema with `syncStatus`, `lastSyncError`, `headCommit`, `repositorySizeBytes`, `hasCredentials` (never a token), the
   keep/clear rule in the update request (omit = keep, explicit null or empty = clear) and the updated credential DECISION text;
   400 codes for scheme/host; branch schema `{ name, headCommit, lastCommitAt, isDefault }`. conventions.md error table rows.
   Re-bundle as `docs/api/README.md` says (`npx @redocly/cli@latest lint docs/api/openapi.yaml`, `bundle ... -o
   docs/api/dist/openapi.bundled.yaml`, and the JSON fixture with `--ext json` copied to
   `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`); lint 0 errors 0 warnings.

## Extra commands

redocly lint 0/0 and bundle without diff after your last edit; every test green (parity tests at 66 with the two 501 stubs).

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
