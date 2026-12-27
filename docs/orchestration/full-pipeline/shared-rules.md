# Shared rules for every worker of this batch (part of every brief; Claude Code and Codex alike)

Section 0 is Pablo's text, verbatim. Where it says "the lead" or "status.md", that is not your job: write your DECISION lines in your report.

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
  linked Git repository (ADR 0009 stays), never execute code from a linked repository.
- Migrations: exactly ONE is allowed, the one of A1 below. If anything else seems to need a schema
  change, do not make it: solve it without one or record it as BLOCKED with the reason.
- Real providers: never call a paid provider. Live runs use local Ollama only; the Claude Code CLI
  provider is exercised only through the fake CLI (ADR 0153).
- If something cannot be done, mark it NOT RUN / FAILED with the evidence in status.md and finish
  everything else.
- Agents. Default worker: Claude Code. Re-run the Codex probe in phase 1; workstreams marked
  "Claude Code or Codex" go to Codex when it passes, under exactly the same policy as Claude Code
  workers (same brief, owned files, commands, Git rules, report, no prompting; approval `never`,
  sandbox allowing writes in its worktree and running dotnet, npm, git and docker). If a Codex
  worker hits a usage limit, dispatch the workstream again to Claude Code. Every brief lists its
  required tests and ADRs by name; reports without them are sent back.
- Time box: two days. The final TFG submission is 10/01/2027 and the evaluation runs in parallel on
  the Minimal profile. Priority: (1) Minimal unchanged, (2) Full works end to end with the stub,
  (3) UI, (4) A1, (5) live observations.

Actual state (contract C1): the one allowed migration already exists in `main`. **This batch makes no migration.**

## Shared rules

- Contract = `docs/orchestration/full-pipeline/contract.md`: section 2 (F0-F8) and C1-C14. Anything it does not settle: `// DECISION:` in code plus
  a line in the report. Never a silent guess, never a question, never `ask`.
- **F0 is the first priority.** A change that moves one byte of a Minimal prompt, one Minimal limit or the Minimal proposal text is a defect.
  Never regenerate the golden files after WS0; never edit `planner.v1.md`, `implementer.v2.md` or `reviewer.v1.md`.
- Smallest change. Existing tests stay green except assertions F5 legitimately changes; list each one with the reason.
- Edit only files you own. List needed changes elsewhere under "Requests outside owned files".
- Nobody edits: `EfUnitOfWork.cs`, `TaskPilotDbContext.cs`, `Persistence/**`, migrations, the model snapshot, `db/init/*`. No new package.
- Lead-only: `*.csproj`, `Directory.*.props`, `packages.lock.json`, `Program.cs`, DI files (you may add your own registration or option
  binding), `docker-compose.yml`, `docs/adr/README.md`, `docs/architecture/README.md`, `docs/api/**` after WS0, `web/package.json` + lockfile,
  `web/src/app/globals.css`.
- Must pass: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress), `dotnet format TaskPilot.slnx
  --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release`; from `web/` (when you touch it) `npm run lint`, `npm run typecheck`,
  `npm run build`, and a raw-colour / arbitrary-value grep of the touched files (zero). Test names have no underscores (CA1707).
- Docker: never `down` the `taskpilot` stack, never remove a volume. Only WS5 uses it.
- Git: AGENTS.md. Commit messages with the `caveman-commit` skill (Conventional Commits), no agent attribution, no `Co-Authored-By`
  trailer even if your harness suggests one, configured identity, own branch only, never push.
- Report: `docs/orchestration/full-pipeline/ws<N>-report.md`, committed, and the same in short in `worker_done`: Summary - Files - Decisions
  implemented (F and C ids) - Tests added (each named) - ADRs - Verification (each command and its result) - DECISION items - Requests
  outside owned files. A report without a test or ADR its brief names is sent back. Say plainly what you did not run.
- A missing dependency folder is not a blocker: run `dotnet restore` / `npm ci` in your worktree.
