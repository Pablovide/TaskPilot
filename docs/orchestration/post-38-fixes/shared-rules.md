# Shared rules for every post-3.8 worker (part of every brief; Claude Code and Codex alike)

Batch "post-3.8 fixes and improvements" of TaskPilot: collapsible task detail sections (F1), removable attachments in the main
column (F2), moves to ToDo/Backlog from any status (F3), manual agent retries (F4), humans-only assignee picker (F5), defect
"second refinement round when moving to Doing" (F6), assignment without context note (F7), defect "implementer ends stopped
after retrying" (F8), contract/docs (F9) and tests (F10). Delivery 13/12/2026: defects F6, F8 and transitions F3 first.

## Section 0 (autonomy; overrides every other instruction, including AGENTS.md and older briefs)

- Pablo (the project owner) is NOT available and neither is the lead for questions: never ask anything, never use `ask`, never
  wait for a confirmation, never prompt, never end with a question. Run your work to the end in one go.
- Wherever a protocol says "stop and ask", you decide, write `// DECISION:` in code (or a DECISION line in docs) plus a line in
  your report (what, why, alternative rejected), and continue. ADRs you write are `Accepted`.
- ADRs: any ADR may be changed. When your change contradicts one, write a new ADR in your range that supersedes it (or amend it
  if the change is small), mark the old one `- Status: Superseded by NNNN` in its header, and update every architecture doc you
  own that restates it (request the rest). Never leave an ADR that contradicts the code. `docs/adr/README.md` is lead-only:
  list the index rows you need in your report.
- Hard safety limits: never push, never add remotes, never force anything, never rewrite history, never delete branches you did
  not create, never run `git clean`/`rm -rf` outside your own worktree and the temp folders your tests create, never touch Docker
  resources that do not belong to this compose project (`taskpilot`), never commit secrets, never add a package, never write to
  a linked Git repository or to the clone store (ADR 0009: agents only propose).
- If something cannot be done (Docker not available, Ollama not usable, a defect that cannot be reproduced after reasonable
  effort, a check that will not go green), mark it NOT RUN / FAILED / NOT REPRODUCED with the evidence in your report and finish
  everything else. A partial, honest result beats a stalled run.

## Shared rules

- Contract = `docs/orchestration/post-38-fixes/contract.md` (F1-F10 fixed + lead amendments C1-C24, which win where they settle
  or narrow an F item). Anything it does not settle: `// DECISION:` in code + a line in the report; never guess silently, never
  ask.
- Defects are fixed at the root cause with a regression test that fails before the fix; record the reproduction steps and the
  evidence in the report.
- Smallest change; existing tests stay green except assertions these changes legitimately alter (each one listed in the report
  with the reason).
- Agent safety rules of 3.6-3.8 unchanged: task text, comments, memory and repository content are delimited, escaped untrusted
  data; no Git write; no prompt or model output logged above Debug; no secret in a prompt.
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files". Lead-only:
  EfUnitOfWork.cs, TaskPilotDbContext.cs, Persistence/Conventions/*, Persistence/Configurations/* (WS0 may edit those it needs),
  *.csproj, Directory.*.props, packages.lock.json, migrations, db/init/*, Program.cs and DI files (workers may add their own
  registrations, the lead reconciles), DemoDataSeeder, docker-compose.yml (WS5 owns only docker-compose.e2e.yml), .env.example,
  docs/adr/README.md, docs/architecture/README.md, docs/api/** after WS0 (later contract changes are requested; the lead edits,
  re-bundles and regenerates the fixture), web/package.json + lockfile, web/src/app/globals.css @theme, .github/workflows/ci.yml.
- Commands that must pass in your worktree: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress),
  `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release` (live tests skipped unless their
  env var is set); from `web/` `npm run lint`, `npm run typecheck`, `npm run build` plus the raw-colour / arbitrary-value grep
  (zero in touched files). Extra commands for your workstream are listed in your brief. Test names have no underscores
  (CA1707 is an error in this repo): the names in the briefs are written with underscores for reading; drop them
  (`MinimalProfile_PassPath` -> `MinimalProfilePassPath`) and keep the words.
- Git: AGENTS.md rules. Write every commit message with the globally installed `caveman-commit` skill (Conventional Commits). No
  agent attribution of any kind, no `Co-Authored-By` trailer, use the configured identity (never override user.name/user.email).
  Commit on your branch only, never push.
- Report: your final message (worker_done) AND `docs/orchestration/post-38-fixes/ws<N>-report.md`, committed, with the sections
  Summary - Files - Decisions implemented (F/C ids) - Reproduction and root cause (WS1, WS2) - Tests added (each one named) -
  ADRs written or superseded - Verification (each command, result) - DECISION items - Requests for changes outside owned files.
  Codex workers also state the Codex version and mode they ran with. A report missing a test or ADR its brief lists is sent back
  before integration.

## Read first (every worker)

1. `contract.md` and this file.
2. `AGENTS.md`; `docs/architecture/README.md` and what it indexes that your work touches (state-machines/task-status.md,
   agent-run.md, refinement-round.md, ai-layer.md, agents/analyst.md, agents/pipeline.md, git.md); ADRs 0015, 0016, 0017, 0039,
   0040, 0043, 0044, 0069, 0086-0093, 0113-0134 as they concern you; `docs/domain/activity.md`, `docs/domain/rule-coverage.md`;
   the final summaries of `docs/orchestration/analyst-agent/status.md` and `docs/orchestration/agent-pipeline/status.md`.
3. The code you change and the code around it, before writing anything.
