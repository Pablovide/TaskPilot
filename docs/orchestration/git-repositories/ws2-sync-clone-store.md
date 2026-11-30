# WS2 - Worker: sync handler, clone store, address filter (agent: Claude Code)

Task 3.5b of TaskPilot ("Git repository access: link a repository per project, read-only clone, bounded repository context for agents"). A member or administrator links one Git repository to a project from the project settings page; the Worker keeps a read-only local clone up to date; agents (3.6/3.7) ask `IRepositoryContextProvider` for a bounded context; nothing ever writes to the remote. Work in the worktree Orca gave you (branched from `feat/git-repositories`).

You own everything that touches Git on disk and the network. ADRs: 0107-0108 (C1). Read `ws0-report.md` first.

## You OWN (exclusive)

- `src/TaskPilot.Infrastructure.Impl/Git/**` EXCEPT `Context/**` (WS3), `GitOptions.cs` + `IRepositoryCloneLocator.cs` (WS0) and
  `RepositoryUrlPolicy.cs` (WS1): the LibGit2Sharp clone store (`IRepositoryCloneStore`), the `IRepositoryCloneLocator`
  implementation, the address filter + a resolver port for tests, the per-link lock, the delete helper (C5), a startup self-check
  that logs the libgit2 version once (G10).
- `src/TaskPilot.Domain.Impl/Projects/Repositories/Sync/**`: `RepositorySyncHandler` (C9): load project + link, check link id,
  `MarkSyncStarted`, save, call the store, `RecordSyncSucceeded` / `RecordSyncFailed`, save; re-check `IRepositoryUrlPolicy`
  (refused -> Failed "Host not allowed"); handle the delete intent; business failures recorded and returned as handled,
  infrastructure exceptions propagate.
- `src/TaskPilot.Worker/RepositorySyncConsumer.cs` (thin RabbitMQ adapter like `AgentRunConsumer`: prefetch 1, manual ack,
  same retry -> DLQ policy) and its registration in the Worker (`Program.cs` is lead-only: add ONE `AddHostedService` line and
  report it).
- Your registrations in the Infrastructure DI extension (Worker side).
- Tests: `src/TaskPilot.Domain.Tests/Projects/Repositories/Sync/**` (handler with fakes) and
  `src/TaskPilot.Api.Tests/Infrastructure/Git/**` except `Context/` (C11). ADRs 0107-0108,
  `docs/orchestration/git-repositories/ws2-report.md`.

NOT yours: the queue declaration and publisher (WS0), API services (WS1), context provider (WS3), compose/Dockerfile (WS4).

## Work

1. **Clone store (G5, C3, C5, C12).** Root `GitOptions.ClonesRoot` (Development default: a temp folder), directory
   `<projectId>/<linkId>` built only from the two ids (never user input). Bare repository, refspec
   `+refs/heads/*:refs/remotes/origin/*`, no checkout, no working tree, no hooks, `core.hooksPath` unset, no submodule recursion, no
   LFS/filters, no tags. Verify depth-1 fetch once more (C3; e.g. `Repository.Clone` with `IsBare` + `FetchOptions.Depth`);
   otherwise full fetch, recorded. Stored remote URL different from the target -> recreate (C12). After a successful sync remove
   sibling link directories of the project. Size measured after fetch: over `MaxRepositorySizeMB` -> delete, "Repository too large".
   Timeout `SyncTimeoutSeconds` enforced (libgit2 fetch is blocking: run it on a worker thread and cancel through the transfer
   progress callback returning false, or equivalent; record how). Default branch missing after fetch -> "Default branch not found".
   Outcome: head sha of the default branch, size, branch snapshot (C7, cap 500). One sync per link at a time (in-process
   `SemaphoreSlim` keyed by link id; multi-instance is a documented limitation).
2. **Credentials (G3).** The store receives the `EncryptedSecret`, unprotects it only inside the LibGit2Sharp credentials callback
   (username per host: `x-access-token` for github.com, `oauth2` for gitlab.com, `x-token-auth` for bitbucket.org, else
   `x-access-token`; DECISION in the ADR); never in the URL, the config, a log, an exception message. Assert in a test that
   `config` of the clone has no token.
3. **Address filter (G2).** Resolve the host (port `IHostAddressResolver`, fake in tests); refuse if ANY address is loopback,
   RFC 1918, 100.64/10, link-local (169.254/16, fe80::/10), unique-local fc00::/7, multicast, unspecified, IPv4-mapped IPv6 of any
   of these, 0.0.0.0/8, the Docker bridge ranges (172.17.0.0/16 is inside RFC 1918; document which ranges you add), and
   site-local/benchmark if you judge it useful (record). Redirects to another host are not followed (libgit2 option
   `FollowRedirects` / `RemoteRedirectMode` if exposed by 0.32.0, else record). Pinning: libgit2's own HTTPS transport resolves
   again, so either implement a LibGit2Sharp `SmartSubtransport` for https on `HttpClient` + `SocketsHttpHandler.ConnectCallback`
   pinned to the checked address with redirects off (preferred if it fits in the time and keeps G3), or record the DNS-rebinding
   residual risk in the ADR. Failure -> "Host not allowed".
4. **Error mapping (G4).** LibGit2Sharp exceptions -> the fixed reasons (auth 401/403 -> "Authentication failed", 404 / not found
   -> "Repository not found", DNS/connect/TLS -> "Network error", timeout); the raw exception text is never stored or returned;
   log only the exception type, project id and link id.
5. **Tests (G12).** Local repositories created with LibGit2Sharp in temp folders (several branches, README, nested folders, a
   binary, a .env, a large file, node_modules) used as file-path remotes through an internal seam (internal + InternalsVisibleTo,
   never reachable from the Api): clone, re-sync after a new commit, branch snapshot, size limit, URL change recreates, sibling
   cleanup, stale link id no-op (handler), lock serialises, delete. Address filter: every blocked range IPv4 and IPv6 + allowed
   public addresses with the fake resolver. Opt-in live test, trait `LiveGit`, skipped unless `TASKPILOT_LIVE_GIT=1`: clone
   https://github.com/octocat/Hello-World.

## Extra commands

Run the live test once with `TASKPILOT_LIVE_GIT=1` (outbound HTTPS works on this machine) and report it.

## Lead notes after WS0 (win over the file lists above)

- Follow the WS0 report's "Notes for WS2": order MarkSyncStarted -> save -> policy -> store; reload the project before
  `RecordSync*`; dispatch on `BasicProperties.Type`; `Url.Value.AbsoluteUri`; skip branch names `BranchName.Create` rejects.
- Record a failure before a message goes to the DLQ when you can (otherwise the link stays `Syncing` and Sync now is refused).
- Own channel: you may make the minimal change to `src/TaskPilot.Infrastructure.Impl/Messaging/RabbitMqConnection.cs` needed for a
  second channel for your consumer (the lead grants it; list it in the report). Do not change the agent-run consumer's behaviour.
- The migration `RepositorySync` and `db/init/010-schema.sql` are already on your base (lead).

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
