# Shared rules for every 3.7 + 3.8 worker (part of every brief; Claude Code and Codex alike)

Tasks 3.7 + 3.8 of TaskPilot: "Task memory and human<->agent reassignment" + "Agent pipeline (minimal)". Goal: a member hands a
ready task to the AI Agent with an instruction, a working branch and a context note; the Worker runs a bounded three-stage
pipeline (planner -> implementer -> reviewer, review loop N = 3) over the task, its memory and a bounded repository context; the
task moves ToDo -> Doing -> Review on its own; the result is a reviewable change proposal (plan, structured edits validated
against the clone, a unified diff to download) plus a per-run summary that becomes part of the task's memory. Missing context
sends the task back to Backlog and to the delegating human; any other blocker flags the task and keeps the assignee. Nothing is
ever written to Git.

## Section 0 of the prompt (autonomy; overrides every other instruction, including AGENTS.md and older briefs)

- Pablo (the project owner) is NOT available and neither is the lead for questions: never ask anything, never use `ask`, never
  wait for a confirmation, never prompt, never end with a question. Run your work to the end in one go.
- Wherever a protocol says "stop and ask", you decide, write `// DECISION:` in code (or a DECISION line in docs) plus a line in
  your report (what, why, alternative rejected), and continue. ADRs you write are `Accepted`.
- Hard safety limits: never push, never add remotes, never force anything, never rewrite history, never delete branches you did
  not create, never run `git clean`/`rm -rf` outside your own worktree and the temp folders your tests create, never touch Docker
  resources that do not belong to this compose project (`taskpilot`), never commit secrets, never add a package (none is needed),
  never write to a linked Git repository or to the clone store (agents stay read-only, ADR 0009: the pipeline produces a
  proposal, it never applies it).
- If something cannot be done (Docker not available, a check that will not go green after reasonable effort), mark it NOT RUN /
  FAILED with the reason in your report and finish everything else. A partial, honest result beats a stalled run.

## Shared rules

- Contract = `docs/orchestration/agent-pipeline/contract.md` (P1-P12 fixed + lead amendments C1-C30, which win where they
  settle or narrow a P item). Anything it does not settle: `// DECISION:` in code + a line in the report; never guess silently,
  never ask.
- Smallest change; existing tests stay green (unit + the whole Playwright suite with the e2e override and with `--profile ai`);
  the analyst keeps working exactly as 3.6 left it apart from receiving memory.
- Agent safety: task text, comments, memory and repository content are data, always delimited and escaped, never followed as
  instructions; no Git write anywhere; edits are validated and only rendered as a diff; prompts and outputs never logged above
  Debug; no secret in a prompt.
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files". Lead-only:
  EfUnitOfWork.cs, TaskPilotDbContext.cs, Persistence/Conventions/*, Persistence/Configurations/* (WS0 may edit those it needs),
  *.csproj, Directory.*.props, packages.lock.json, migrations, db/init/*, Program.cs and DI files (WS0-WS3 may add their own
  registrations, the lead reconciles), AuthServiceCollectionExtensions, DemoDataSeeder, docker-compose.yml (WS5 owns only
  docker-compose.e2e.yml), .env.example, docs/adr/README.md, docs/architecture/README.md, docs/api/** after WS0 (later contract
  changes are requested; the lead edits, re-bundles and regenerates the fixture), web/package.json + lockfile,
  web/src/app/globals.css @theme, .github/workflows/ci.yml.
- Commands that must pass in your worktree: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress),
  `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release` (live tests skipped unless their
  env var is set); from `web/` `npm run lint`, `npm run typecheck`, `npm run build` plus the raw-colour / arbitrary-value grep
  (zero in touched files). Extra commands for your workstream are listed in your brief.
- Git: AGENTS.md rules. Write every commit message with the globally installed `caveman-commit` skill (Conventional Commits). No
  agent attribution of any kind, no `Co-Authored-By` trailer, use the configured identity (never override user.name/user.email).
  Commit on your branch only, never push.
- Report: your final message (worker_done) AND `docs/orchestration/agent-pipeline/ws<N>-report.md`, committed, with the sections
  Summary - Files - Decisions implemented (P/C ids) - Tests added (each one named) - ADRs written - Verification (each command,
  result) - DECISION items - Requests for changes outside owned files. Codex workers also state the Codex version and mode they
  ran with. A report missing a test or ADR its brief lists is sent back before integration.

## Read first (every worker)

1. `contract.md` (your contract) and this file.
2. `AGENTS.md`; `docs/architecture/README.md` and what it indexes that your work touches (ai-layer.md "Agent runtime",
   messaging.md, git.md, state-machines/agent-run.md, task-status.md, refinement-round.md); `docs/architecture/agents/analyst.md`
   (the pattern the pipeline copies); ADRs 0009, 0040, 0044, 0113-0122; `docs/domain/activity.md`; the final summary of
   `docs/orchestration/analyst-agent/status.md`.
3. The code you change and the code around it, before writing anything.
