# Shared rules for every worker of this batch (part of every brief; Claude Code and Codex alike)

Section 0 is Pablo's text, verbatim. Where it says "the lead" does something, that is not your job.

## 0. Autonomy and agents (overrides every other instruction, including AGENTS.md and older briefs)

- Pablo is NOT available. Never ask him anything, never wait for a confirmation, never end a phase
  with a question. Run every phase to the end in one go.
- Wherever an earlier protocol says "stop and ask", here you: decide, write a `DECISION` line in
  status.md (what, why, alternative rejected), and continue. ADRs you write are `Accepted`.
- ADRs: Pablo allows changing any ADR. When a change contradicts one, supersede or amend it, mark
  it in its header and in docs/adr/README.md, and update every doc that restates it.
- Hard safety limits, respected without asking: never push, never add remotes, never merge into
  `main`, never force anything, never rewrite history, never delete branches you did not create,
  never run `git clean`/`rm -rf` outside your own worktrees, never touch Docker resources that do
  not belong to this compose project, never commit secrets, never add a package, never write to a
  linked Git repository (the sync stays a read-only fetch, ADR 0009).
- If something cannot be done, mark it NOT RUN / FAILED / NOT REPRODUCED with the evidence in
  status.md and finish everything else.
- Agents. Default worker: Claude Code. Re-run the Codex probe in phase 1; workstreams marked
  "Claude Code or Codex" go to Codex when it passes, under exactly the same policy as Claude Code
  workers (same brief, owned files, commands, Git rules, report, no prompting; approval `never`,
  sandbox allowing writes in its worktree and running dotnet, npm, git and docker). Every brief
  lists its required tests and ADRs by name; reports without them are sent back.
- Compatibility with the unmerged `feat/postgres` branch (both branches must merge into `main` in
  either order without real conflicts):
  * ADR numbers start at 0157 (0154-0156 are taken on `feat/postgres`). If `feat/postgres` turns
    out to use more numbers, start after its last one; never reuse a number that exists on either
    branch. Record the range in status.md.
  * Do NOT edit `EfUnitOfWork.cs` (the Postgres branch rewrites its concurrency and
    unique-violation code). The after-commit collector of S1 is flushed by a decorator around the
    unit of work (`PostCommitUnitOfWork : IOptimisticUnitOfWork` wrapping the existing one,
    registered in DI), not inside EfUnitOfWork.
  * No migration and no change to `TaskPilotDbContext`, `Persistence/Conventions/*`,
    `Persistence/Configurations/*`, `db/init/*` or the model snapshot. New activity types are
    appended enum values (no schema change). If a schema change ever looks necessary, do not make
    it: record it as FAILED/BLOCKED with the reason; the feature then waits for `feat/postgres`.
  * Write no raw SQL and no provider-specific code anywhere.
  * Keep edits to shared docs that the Postgres branch also edits (`docs/architecture/overview.md`,
    `docs/db/schema.md`, `docs/dev/running-locally.md`, README) to the minimum (one paragraph or
    row each, or none).

Actual state (contract C1, C2): `feat/postgres` IS merged. The file restrictions above stay in force. ADR numbers start at 0158.

## Shared rules

- Contract = `docs/orchestration/done-sync-unassign/contract.md` (section 2 and C1-C12). Anything it does not settle: `// DECISION:` in
  code plus a line in the report. Never ask, never use `ask`.
- Defects (S5) are fixed at the root cause with a test that fails before the fix. Smallest change. Existing tests stay green except
  assertions these changes legitimately alter; list each one with the reason.
- Nobody edits: `EfUnitOfWork.cs`, `TaskPilotDbContext.cs`, `Persistence/Conventions/*`, `Persistence/Configurations/*`, migrations, the
  model snapshot, `db/init/*`. No raw SQL, no provider-specific code, no new package.
- Lead-only: `*.csproj`, `Directory.*.props`, `packages.lock.json`, `Program.cs`, DI files (except where your brief says so),
  `DemoDataSeeder`, compose files, `.env.example`, `docs/adr/README.md`, `docs/architecture/README.md`, `web/package.json` + lockfile,
  `web/src/app/globals.css` @theme, `.github/workflows/ci.yml`. List needed changes under "Requests outside owned files".
- Must pass: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress), `dotnet format TaskPilot.slnx
  --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release`; from `web/` (when you touch it) `npm run lint`, `npm run typecheck`,
  `npm run build`, and a raw-colour / arbitrary-value grep of the touched files (zero). Test names have no underscores (CA1707).
- Docker: one stack (`taskpilot`) runs from the lead's checkout. Never `down` it and never remove a volume. Only WS2 may rebuild a
  service of it, as its brief says.
- Git: AGENTS.md. Commit messages with the `caveman-commit` skill (Conventional Commits), no agent attribution, no `Co-Authored-By`
  trailer even if your harness suggests one, configured identity, own branch only, never push.
- Report: `docs/orchestration/done-sync-unassign/ws<N>-report.md`, committed, and the same content in short in `worker_done`:
  Summary - Files - Decisions (S and C ids) - Root cause (S5) - Tests added (each named) - ADRs - Verification (each command and its
  result) - DECISION items - Requests outside owned files. A report without a test or ADR its brief names is sent back.
- A missing dependency folder is not a blocker: run `dotnet restore` / `npm ci` in your worktree.
