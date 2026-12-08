# Shared rules (every worker, Claude Code and Codex alike)

## Section 0 (autonomy and safety, overrides AGENTS.md and older briefs)

- Pablo is NOT available. Never ask anything, never use `ask`, never prompt, never wait for a confirmation. Anything the
  contract does not settle: decide, `// DECISION:` in code + a line in your report (what, why, alternative rejected).
- Hard limits: never push, never add remotes, never force, never rewrite history, never delete branches you did not create,
  never `git clean` / `rm -rf` outside your worktree and temp folders you create, never touch Docker resources outside this
  compose project (`taskpilot`), never add a NuGet or npm package to the repository (the CLI goes into the api/worker IMAGES
  only), never write to a linked Git repository (ADR 0009).
- Secrets: `TASKPILOT_CLAUDE_CODE_TOKEN` is a real credential if present. Never print it or write it anywhere; pass it only as
  an environment variable; scrub `session_id`, ids and anything token-like from recorded CLI output.
- If something cannot be done, mark it NOT RUN / FAILED with the reason in your report and finish everything else.

## Rules

- Contract = `contract.md` (section 2 + amendments A1-A17). Smallest change; existing tests stay green; Ollama behaviour
  unchanged.
- Security: the credential never appears in arguments, logs (any level), exceptions, responses, fixtures, screenshots or
  commits; the CLI never gets a tool, an MCP server, a repository working directory or the host's HOME; untrusted content
  (tasks, comments, repository files, memory) reaches the CLI only through stdin, already delimited by the PromptBuilder;
  prompts and outputs only at Debug in Development.
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files". Lead-only:
  EfUnitOfWork.cs, TaskPilotDbContext.cs, Persistence/Conventions/*, Persistence/Configurations/* (WS0 may edit those it
  needs), *.csproj, Directory.*.props, packages.lock.json, migrations, db/init/*, Program.cs and DI files (workers may add their
  own registrations in their own extension classes; the lead reconciles), AuthServiceCollectionExtensions, DemoDataSeeder,
  docker-compose.yml (WS5 owns only docker-compose.e2e.yml; WS3 requests compose changes), docs/adr/README.md,
  docs/architecture/README.md, docs/api/** after WS0, web/package.json + lockfile, web/src/app/globals.css @theme,
  .github/workflows/ci.yml.
- Commands that must pass in your worktree: from src/ `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress),
  `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release` (live tests skipped unless their
  variable is set); from web/ `npm run lint`, `npm run typecheck`, `npm run build` plus the raw-colour / arbitrary-value grep
  (zero in touched files). Test names have no underscores (CA1707).
- Git: AGENTS.md rules: commit messages with the `caveman-commit` skill style (Conventional Commits, terse), the configured
  identity, NO agent attribution, NO `Co-Authored-By` trailer; commit on your branch only; never push.
- Report (final message + `docs/orchestration/claude-code-provider/ws<N>-report.md`, committed): Summary - Files - Decisions
  implemented (C/A ids) - Tests added (each named) - ADRs written - Verification (each command, result) - DECISION items -
  Requests for changes outside owned files. Codex workers also state version and mode. A report missing a listed test or ADR
  is sent back. Finish with `worker_done` carrying the report summary.
