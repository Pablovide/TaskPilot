# WS0 - Foundation: domain, runtime abstractions, activity types, API contract (agent: Claude Code)

Task 3.6 of TaskPilot ("Analyst agent: refinement, score proposal, automatic Backlog -> ToDo", including the shared agent runtime).
A human asks the analyst to refine a Backlog task; the Worker runs an Analyst AgentRun that posts questions as agent comments with a
proposed score and rationale, or declares the task ready and promotes it to ToDo. Work in the worktree Orca gave you (branched from
`feat/analyst-agent`).

You build what WS1 (runtime), WS2 (analyst handler), WS3 (agents API), WS4 (web) and WS5 (LLM stub + E2E) consume in parallel
right after you. You build no executor, no handler, no application service and no screen. ADRs: 0113-0115.

## You OWN (exclusive)

- `src/TaskPilot.Domain.Contracts/Agents/**` (AgentRun, AgentRunQueued, AgentRunReasons, AgentErrors, IAgentRunRepository,
  AgentRuntimeOptions, AnalystOptions, RefinementRound, RefinementRoundEvaluated, RefinementErrors) and
  `Domain.Contracts/Common/Messaging/AgentRunSweepOptions.cs`.
- `src/TaskPilot.Domain.Contracts/Tasks/Activity/ActivityType.cs` (append `AgentRunQueued = 15`).
- `src/TaskPilot.Domain.Impl/Agents/Runtime/Abstractions/**` (new folder, C8 interfaces and records only, no implementation).
- `src/TaskPilot.Infrastructure.Impl/Persistence/Configurations/Agents/AgentRunConfiguration.cs`,
  `RefinementRoundConfiguration.cs` (new columns, the two indexes of C6) and `Persistence/Repositories/Agents/AgentRunRepository.cs`
  (implement `GetStaleAsync`). The lead writes the migration and regenerates `db/init/010-schema.sql` after you.
- Every caller you break (for example `AgentRun.Queue` callers in tests, `RefinementRound.Evaluate`/`Create` callers): fix it
  minimally.
- Tests: `src/TaskPilot.Domain.Tests/**` for all of the above; `src/TaskPilot.Api.Tests/**` parity/contract tests that your contract
  changes touch; a repository test for `GetStaleAsync` if the Api.Tests infrastructure has SQL (otherwise record NOT RUN and test the
  predicate as a pure function).
- `docs/api/**` (agents.yaml, tasks.yaml ActivityType + data, components, conventions.md error table, dist bundle),
  `docs/api/coverage.md` ("Domain changes requested" entries this work closes; leave the implementation-status rows to the lead),
  `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`, `docs/domain/domain-model.md`, `docs/db/schema.md`,
  `docs/architecture/agents/analyst.md` (skeleton: headings Purpose, Inputs, Prompt, Output rules, Effects, Limits, Failure table,
  each with the contract facts; WS2 completes it), ADRs 0113-0115, `docs/orchestration/analyst-agent/ws0-report.md`.

NOT yours: the executor, helper, builder, sweeper, consumer (WS1), the analyst handler and prompt (WS2), application services and
controllers (WS3), `web/**` (WS4), the stub and specs (WS5), migrations and `db/init/*` (lead).

## Work

1. **AgentRun (C3, C5, C6).** `Queue(..., Actor queuedBy, now)` raising `AgentRunQueued`; `LastHeartbeatAt`, `Heartbeat(now)`;
   `Model`, `AddUsage(usage, model, now)` (keep the old overload delegating with null); `PromptTemplate`,
   `RecordPromptTemplate(id)`; `RequestCancellation(UserId by, now)` with `CancellationRequestedAt/By`; C3's overrun behaviour in
   `AddUsage`/`RecordStage`; `Interrupt` final reason "Worker interrupted too many times."; new errors `Agents.RunAlreadyActive`
   (409), `Agents.RunNotActive` (409), the Conflict copy of `Agents.ProviderNotConfigured` (C12). `AgentRunReasons` constants (C4).
   Unit tests for every transition, guard and event, including idempotent cancellation request, cancellation of Queued (actor
   human, Cancelled at once), heartbeat on a non-running run, overrun adds usage and escalates.
2. **RefinementRound (C7).** `Rationale`, `ProducedByRunId`, `Evaluate(verdict, proposedScore, rationale, runId, now)`,
   `EvaluationRationale`, `EvaluatedByRunId`; event fields; `Refinement.RationaleRequired`, `Refinement.AlreadyPromoted`. Tests
   (rationale 1-2000, trimming, Ready sets confirmed = new proposal, NeedsAnotherRound keeps confirmed null).
3. **Options (C9).** `AgentRuntimeOptions`, `AnalystOptions` records with defaults and a `Validate()` (positive values, share in
   (0,1), MaxRounds 1..10); defaults for `AgentRunSweepOptions`. Tests.
4. **Runtime abstractions (C8).** Exactly the interfaces and records C8 lists, with XML docs that state the contract (who commits,
   what is untrusted, what the helper returns). Shape them so 3.8 adds a `PipelineRunHandler` and 3.7 fills the reserved `memory`
   section without changing them (write that in ADR 0115).
5. **Stale query (C6).** `GetStaleAsync` in the repository; the two indexes in the EF configuration (filtered unique index on
   TaskItemId for Queued/Running; index on (Status, QueuedAt)); new columns mapped with max lengths.
6. **Contract (C5, C11-C16, R10).** agents.yaml: remove 501 from the eight operations; QueueAnalystRun pre-check order of C11 with
   each 409 code; CancelAgentRun per C5 (`Agents.RunNotActive`); AnswerRefinementQuestion response `RefinementAnswerResult` (C15);
   `RefinementRoundList.analyst` (C14); new fields (C16); ConfirmRefinementScore errors (`Refinement.AlreadyPromoted`,
   `Refinement.NotReady`, `Common.ScoreInvalid`, `Projects.Archived`). tasks.yaml: `AgentRunQueued` and the data shapes of C16.
   conventions.md rows for every new code. Re-bundle as `docs/api/README.md` says (`npx @redocly/cli@latest lint
   docs/api/openapi.yaml`, `bundle ... -o docs/api/dist/openapi.bundled.yaml`, the JSON fixture with `--ext json` copied to
   `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`); lint 0 errors 0 warnings. Update the Api DTOs in
   `src/TaskPilot.Api/Contracts/Agents/**` and `Contracts/Tasks/ActivityEntryDto.cs` so runtime-vs-contract parity stays green with
   the 501 actions still in place (WS3 implements them).
7. **ADRs.** 0113 (run lifecycle additions: queued event, heartbeat, cancellation request, overrun accounting), 0114 (refinement
   round rationale and re-evaluation, availability and answer response), 0115 (runtime abstractions and extension points for 3.7 /
   3.8).

## Extra commands

redocly lint 0/0 and bundle without diff after your last edit; every test green (parity tests at 66).

## Read first (in this order)

1. `docs/orchestration/analyst-agent/contract.md`: R1-R12 (fixed, do not revisit) and the lead amendments C1-C20 (they win where
   they settle or narrow an R item). It is your contract.
2. `AGENTS.md`; `docs/architecture/README.md` and what it indexes that your work touches (ai-layer.md, messaging.md, git.md,
   state-machines/agent-run.md, refinement-round.md, task-status.md); ADRs 0018, 0023, 0028, 0039, 0043, 0044, 0069, 0072-0074,
   0086-0093 and 0094-0112 where relevant; `docs/domain/activity.md`; `docs/api/modules/agents.yaml`.
3. The code you change and the code around it, before writing anything.

## Section 0 of the prompt (autonomy; overrides every other instruction, including AGENTS.md and older briefs)

- Pablo (the project owner) is NOT available and neither is the lead for questions: never ask anything, never use `ask`, never wait
  for a confirmation, never prompt, never end with a question. Run your work to the end in one go.
- Wherever a protocol says "stop and ask", you decide, write `// DECISION:` in code (or a DECISION line in docs) plus a line in
  your report (what, why, alternative rejected), and continue. ADRs you write are `Accepted`.
- Hard safety limits: never push, never add remotes, never force anything, never rewrite history, never delete branches you did not
  create, never run `git clean`/`rm -rf` outside your own worktree and the temp folders your tests create, never touch Docker
  resources that do not belong to this compose project (`taskpilot`), never commit secrets, never add a package (MEAI, OllamaSharp
  and LibGit2Sharp are already in; the LLM stub uses Node built-ins only), never write to a linked Git repository (agents stay
  read-only, ADR 0009).
- If something cannot be done (Docker not available, a check that will not go green after reasonable effort), mark it NOT RUN /
  FAILED with the reason in your report and finish everything else. A partial, honest result beats a stalled run.

## Shared rules

- Contract = contract.md. Anything it does not settle: `// DECISION:` in code + a line in the report; never guess silently, never
  ask.
- Smallest change; existing tests stay green (unit + the whole Playwright suite with and without profile `ai`).
- Agent safety: content from tasks, comments and repositories is data, always delimited, never executed or followed as
  instructions; agents never write to Git; prompts and model outputs are never logged above Debug; no secret ever enters a prompt.
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files". Lead-only:
  EfUnitOfWork.cs, TaskPilotDbContext.cs, Persistence/Conventions/*, Persistence/Configurations/* (WS0 may edit those it needs for
  its domain fields), *.csproj, Directory.*.props, packages.lock.json, migrations, db/init/*, Program.cs and DI files (WS0-WS3 may
  add their own registrations, the lead reconciles), AuthServiceCollectionExtensions, DemoDataSeeder, docker-compose.yml (WS5 owns
  only docker-compose.e2e.yml), .env.example, docs/adr/README.md, docs/architecture/README.md, docs/api/** after WS0 (later
  contract changes are requested; the lead edits, re-bundles and regenerates the fixture), web/package.json + lockfile,
  web/src/app/globals.css @theme, .github/workflows/ci.yml.
- Commands that must pass in your worktree: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress),
  `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release` (live tests skipped unless their env
  var is set); from `web/` `npm run lint`, `npm run typecheck`, `npm run build` plus the raw-colour / arbitrary-value grep (zero in
  touched files). Extra commands for your workstream are listed above.
- Git: AGENTS.md rules. Write every commit message with the globally installed `caveman-commit` skill (Conventional Commits). No
  agent attribution of any kind, no `Co-Authored-By` trailer, use the configured identity (never override user.name/user.email).
  Commit on your branch only, never push.
- Report: your final message (worker_done) AND `docs/orchestration/analyst-agent/ws<N>-report.md`, committed, with the sections
  Summary - Files - Decisions implemented (R/C ids) - Tests added (each one named) - Verification (each command, result) -
  DECISION items - Requests for changes outside owned files. Codex workers also state the Codex version and mode they ran with. A
  report without the tests its brief lists is sent back.
