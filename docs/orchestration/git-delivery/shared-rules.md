# Shared rules for every worker of this batch (part of every brief; Claude Code and Codex alike)

Section 0 is Pablo's text, verbatim. Where it says "the lead" or "status.md", that is not your job: write your DECISION lines in your report.

## 0. Autonomy and agents (overrides every other instruction, including AGENTS.md and older briefs)

- Pablo is NOT available. Never ask him anything, never wait for a confirmation, never end a phase
  with a question. Run every phase to the end in one go.
- Wherever an earlier protocol says "stop and ask", here you: decide, write a `DECISION` line in
  status.md (what, why, alternative rejected), and continue. ADRs you write are `Accepted`.
- ADRs: Pablo allows changing any ADR. This batch SUPERSEDES ADR 0009 (read-only repository
  access) and amends every ADR and doc that says that nothing is written to Git. Never leave one
  that contradicts the code.
- Two different things, do not mix them up:
  * The PRODUCT you build pushes to the repository linked by a user, under the rules of section 2.
  * YOU and your workers never push the TaskPilot repository, never add remotes, never merge into
    `main`, never force anything, never rewrite history, never delete branches you did not create.
- No test, script or manual check may write to a real Git service: no push and no pull request to
  github.com, gitlab.com or bitbucket.org, not even to a throwaway repository, and never use a
  credential found on this machine (git credential manager, gh, environment, .env). All writes in
  tests go to the simulated services of G9. The opt-in live test exists for Pablo and is NOT RUN.
- Also: never run `git clean`/`rm -rf` outside your own worktrees, never touch Docker resources
  that do not belong to this compose project, never commit secrets, never add a NuGet or npm
  package, never execute code from a linked repository.
- Migrations: exactly ONE, holding every schema change of this batch.
- If something cannot be done, mark it NOT RUN / FAILED with the evidence in status.md and finish
  everything else.
- Agents. Default worker: Claude Code. Re-run the Codex probe in phase 1; workstreams marked
  "Claude Code or Codex" go to Codex when it passes, under exactly the same policy as Claude Code
  workers (same brief, owned files, commands, Git rules, report, no prompting; approval `never`,
  sandbox allowing writes in its worktree and running dotnet, npm, git and docker). If a Codex
  worker hits a usage limit, dispatch the workstream again to Claude Code. Every brief lists its
  required tests and ADRs by name; reports without them are sent back.
- Time box: code frozen on 03/01/2027 (final TFG submission 10/01/2027). Priority: (1) the push
  spike, (2) commit + push + GitHub pull request + UI, (3) safety rules and their tests, (4) GitLab
  and Bitbucket. If (4) does not fit, those hosts keep the push without a pull request; record it.

## Shared rules

- Contract = `docs/orchestration/git-delivery/contract.md`: section 2 (G0-G10) and the amendments (C ids). Anything it does not settle: `// DECISION:` in
  code plus a line in the report. Never a silent guess, never a question, never `ask`.
- **No write to a real Git service, ever.** Writes go only to a server on loopback or inside the compose network that the tests start themselves. Reading public
  vendor documentation is fine. Never read or use a credential of this machine. Every `git` process a test starts runs with `GIT_CONFIG_NOSYSTEM=1`,
  `GIT_CONFIG_GLOBAL` pointing to an empty file, `GIT_TERMINAL_PROMPT=0` and no credential helper.
- **With agent push off, nothing changes**: same API results (plus the new fields), same patch, same prompts, same UI. Never regenerate the Minimal golden prompts.
- Smallest change. Existing tests stay green; each assertion you must change is listed with the reason.
- Edit only files you own. List needed changes elsewhere under "Requests outside owned files".
- Lead-only: `EfUnitOfWork.cs`, `TaskPilotDbContext.cs`, `Persistence/Conventions/*`, `*.csproj`, `Directory.*.props`, `packages.lock.json`, `Program.cs` and DI files
  (you may add your own registration or option binding), `docker-compose.yml`, `docs/adr/README.md`, `docs/architecture/README.md`, `docs/api/**` after WS0,
  `web/package.json` + lockfile, `web/src/app/globals.css`. No new package. The migration, snapshot and `db/init` belong to WS0 only.
- Must pass: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress), `dotnet format TaskPilot.slnx --verify-no-changes`,
  `dotnet test TaskPilot.slnx -c Release`; from `web/` (when you touch it) `npm run lint`, `npm run typecheck`, `npm run build`, and a raw-colour /
  arbitrary-value grep of the touched files (zero). Test names have no underscores (CA1707). Independent checks may run in parallel; other workers share this
  machine, so not more than two heavy commands at once.
- Tests that need a `git` binary find it on PATH and work on Windows (Git for Windows) and on the Linux CI runner. The product never starts `git`.
- Docker: never `down` the `taskpilot` stack, never remove a volume you did not create. Only WS5 uses the stack.
- Git: AGENTS.md. Commit messages with the `caveman-commit` skill (Conventional Commits), no agent attribution, no `Co-Authored-By` trailer even if your
  harness suggests one, configured identity, own branch only, never push.
- Report: `docs/orchestration/git-delivery/ws<N>-report.md`, committed, and the same in short in `worker_done`: Summary - Files - Decisions implemented (G and C
  ids) - Tests added (each named) - ADRs - Verification (each command and its result) - DECISION items - Requests outside owned files. A report without a
  test or ADR its brief names is sent back. Say plainly what you did not run.
- A missing dependency folder is not a blocker: run `dotnet restore` / `npm ci` in your worktree. Delete your test repositories and `bin`/`obj` leftovers in temp folders.
