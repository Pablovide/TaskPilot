# Shared rules for every PostgreSQL migration worker brief

Copy this whole file into every brief, together with the worker's own task section.

## 0. Autonomy and agents (overrides every other instruction, including AGENTS.md and older briefs)

- Pablo is NOT available. Never ask him anything, never wait for a confirmation, never end your
  turn with a question to him. Decide, write a `// DECISION:` comment at the point in the code and
  a matching line in your final report, and continue.
- ADRs: you may change any ADR. Every ADR, architecture doc or dev doc you touch that says SQL
  Server, rowversion, sqlcmd or T-SQL must be superseded, amended or updated for your area; never
  leave one that contradicts the code you just wrote.
- Packages: this batch is explicitly allowed to ADD `Npgsql.EntityFrameworkCore.PostgreSQL`
  (version 10.0.4, matching EF Core 10.0.x, pinned centrally in `Directory.Packages.props`) and to
  REMOVE `Microsoft.EntityFrameworkCore.SqlServer` and the `Microsoft.Data.SqlClient` transitive
  pins (`System.Security.Cryptography.Pkcs`, `Microsoft.Bcl.Cryptography` — check after removing
  SqlServer whether `dotnet restore` still needs them for another reason before deleting the pins).
  No other package is added. Regenerate lock files with `dotnet restore --force-evaluate` from
  `src/`; locked-mode restore (`dotnet restore --locked-mode`) must be green.
- Hard safety limits, respected without asking: never push, never add remotes, never merge into
  `main`, never force anything, never rewrite history, never delete branches you did not create,
  never run `git clean`/`rm -rf` outside your own worktree, never touch Docker resources that do
  not belong to the `taskpilot` compose project (removing this project's old SQL Server volumes is
  allowed), never commit secrets, never write to a linked Git repository.
- If something cannot be done (a check that will not go green after reasonable effort), mark it
  NOT RUN / FAILED with the evidence in your report and finish everything else you own.
- No agent prompting: run to completion in one go, end with your report.

## Contract

The fixed decisions for this whole batch are `docs/orchestration/postgres-migration/contract.md`
(D1-D11 plus lead notes with the concrete inventory). Read it before touching any file. Anything
it does not settle: `// DECISION:` in code + a line in your report; never guess silently, never
stop to ask.

## Behaviour

- Smallest change; no behaviour change visible through the API except what D2 and D4 make
  unavoidable (list each one, with the reason, in your report).
- Existing tests stay green except assertions these changes legitimately alter (list each one
  with the reason in your report).

## Ownership

- Do not edit files you do not own (see your brief's "Owns" list). List any change you need in a
  file you don't own under "Requests for changes outside owned files" in your report — do not make
  the edit yourself.
- Lead-only files (do not edit unless your brief's "Owns" explicitly grants an exception):
  `*.csproj`, `Directory.*.props`, `packages.lock.json` (WS0 is explicitly granted this one for the
  package swap), `Program.cs` and DI registration files (WS0 is explicitly granted the DbContext
  registration points only), `docs/adr/README.md`, `docs/architecture/README.md`,
  `web/package.json` + lockfile.

## Commands that must pass in your worktree

- From `src/`: `~/.dotnet/dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress a
  warning to make this pass), `~/.dotnet/dotnet format TaskPilot.slnx --verify-no-changes`,
  `~/.dotnet/dotnet test TaskPilot.slnx -c Release`.
- From `web/`: `npm run lint`, `npm run typecheck`, `npm run build`.
- If your brief owns compose files: also `docker compose config` (use
  `/Users/pabloviturrodelavaud/.docker/bin/docker` if `docker` is not on PATH yet in your shell —
  the lead added `~/.docker/bin` to `.zprofile` and `~/.dotnet` to `.zshrc`, a brand-new shell
  should already have both) for every override combination used in docs/CI.
- If your brief owns live-SQL tests: also the live tests against the running Postgres
  (`TASKPILOT_PG_TEST`).
- `dotnet` may not be on PATH in a shell that predates this session's install: it is at
  `~/.dotnet/dotnet` (`DOTNET_ROOT=~/.dotnet`); a new shell started after this session's first
  commands should already have it on PATH via `~/.zshrc`.

## Git

- AGENTS.md rules (caveman-commit skill if present, no agent attribution, no Co-Authored-By, use
  the repo's configured git identity).
- Commit on your own branch only. Never push.

## Report

Produce both:
1. A final message to your dispatcher summarizing the same content.
2. A committed file `docs/orchestration/postgres-migration/<your-slug>-report.md` with these
   sections, in order: Summary - Files - Decisions implemented (D-ids) - Tests added (each named)
   - ADRs written or superseded - Verification (each command, its result) - DECISION items -
   Requests for changes outside owned files.

A report missing a required test or ADR is sent back before integration — get it right the first
time: name every test you add explicitly (file + test name), and list every ADR you write or
amend by number.
