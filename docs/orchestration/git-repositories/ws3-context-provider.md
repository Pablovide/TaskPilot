# WS3 - Repository context provider (agent: Claude Code)

Task 3.5b of TaskPilot ("Git repository access: link a repository per project, read-only clone, bounded repository context for agents"). A member or administrator links one Git repository to a project from the project settings page; the Worker keeps a read-only local clone up to date; agents (3.6/3.7) ask `IRepositoryContextProvider` for a bounded context; nothing ever writes to the remote. Work in the worktree Orca gave you (branched from `feat/git-repositories`).

You implement `IRepositoryContextProvider` (G7). ADR: 0109 (C1). Read `ws0-report.md` first. You do not depend on WS2's code:
you read clones through WS0's internal `IRepositoryCloneLocator` (faked in your tests) and build your own local bare repositories
in temp folders.

## You OWN (exclusive)

- `src/TaskPilot.Infrastructure.Impl/Git/Context/**`: the adapter, exclusion rules (one class, G7), ranking, tree rendering,
  delimiter escaping, an internal seam that builds a context from a local repository path (tests only); its registration (Worker
  side; the lead reconciles).
- Tests: `src/TaskPilot.Api.Tests/Infrastructure/Git/Context/**` (C11). ADR 0109,
  `docs/orchestration/git-repositories/ws3-report.md`.

NOT yours: ports (WS0), clone store / locator implementation (WS2), anything else.

## Work

1. **Resolution.** Load the project's link (default branch, URL for the header, sync status, link id) read-only; no successful sync
   or no clone -> `Projects.RepositoryNotSynced`; branch null -> default; branch absent in `refs/remotes/origin/*` ->
   `Projects.BranchNotFound`. Read only through the object database (commit tree walk, blob reads): never checkout, never a
   working tree, never run anything.
2. **Content (G7)** in order until the budget is spent: header (host/owner/name, branch, commit sha); compact tree (collapse beyond
   depth 4 and beyond 200 entries, with counts); README (first `README.*` at the root, truncated); relevant files: lowercase query
   terms, identifiers split on camelCase/snake_case/kebab and path separators; path/name matches score, content matches for the
   top-N path candidates (N fixed, record), `pathHints` boost, ties by shorter path then ordinal path; per-file cap 25% of the
   remaining budget with an explicit `[truncated]` marker. `Files` lists (path, tokens, truncated); `Omitted` counts candidates
   skipped by the budget. Never exceed the budget (`ITokenEstimator`, C6): test it with many budgets.
3. **Exclusions (G7)** in one place with unit tests: binary (NUL in the first 8 KB or known extensions), files > 1 MB,
   node_modules, bin, obj, dist, build, .git, vendor, `*.min.*`, lock files (package-lock.json, yarn.lock, pnpm-lock.yaml,
   packages.lock.json, Cargo.lock, poetry.lock, Gemfile.lock, composer.lock...), `.env*`, `*.pem`, `*.key`, `*.pfx`, `id_rsa*`,
   `appsettings.Production*.json`, `*.secrets.*`. Excluded files are never read beyond what the binary check needs, and appear in
   the tree only if you decide so (record; secret-looking names are harmless in a tree but you may hide them).
4. **Delimiters (G7).** `<file path="...">...</file>` (or equivalent) with the path attribute escaped and any sequence that could
   close or open the delimiter inside content escaped; no instruction text. ADR: repository text is data; the read-only design
   limits the effect of injected content.
5. **Determinism.** Same commit + request -> byte-identical output (ordinal sorting everywhere, no dictionary order, no time).
6. **Tests (G12)** through the internal path seam: determinism, budget never exceeded, every exclusion, escaping, truncation marker,
   branch selection, `Omitted`, not-synced and branch-not-found errors, README pick, tree collapse; plus your token counts at
   budgets 2k / 8k / 32k on a fixture repository in the report.

## Lead notes after WS0 (win over the file lists above)

- "Synced" is `RepositoryLink.HasSuccessfulSync`, not `HeadCommit` (null after a default-branch change). Register
  `ITokenEstimator` -> `CharacterTokenEstimator` with your provider. `RepositoryContextResult.Commit` is a string (WS0).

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
