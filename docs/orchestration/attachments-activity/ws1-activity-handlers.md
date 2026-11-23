# WS1 - Activity handlers (agent: Claude Code)

Task 3.4 of TaskPilot. WS0 is merged into `feat/attachments-activity`: the in-process dispatcher is real, handlers are found by an
assembly scan of Domain.Impl, `IDomainEventHandler<T>.HandleAsync` returns `Task<Result>`, the new events exist, ActivityType has
values 10-14 and `docs/domain/activity.md` fixes the `data` schema per type. You write the twelve activity handlers that turn task
events into `ActivityEntry` rows in the same unit of work, and you document the now-real choreography. WS2 (attachments/links
backend) and WS3 (web) work in parallel with you on disjoint files. Work in the worktree Orca gave you.

First read `docs/orchestration/attachments-activity/ws0-report.md` ("API for WS1/WS2/WS3" is binding) and `docs/domain/activity.md`.

## You OWN (exclusive)

- `src/TaskPilot.Domain.Impl/Tasks/Activity/**` (new): one handler class per event, a shared `ActivityData` serializer (System.Text.Json
  source generation `JsonSerializerContext` or one static `JsonSerializerOptions` with camelCase, no indentation, `v: 1`) and any
  small helper.
- `src/TaskPilot.Domain.Tests/Tasks/Activity/**` new test files (do not rewrite `ActivityEntryTests.cs`; add beside it).
- `docs/architecture/messaging.md` (dispatcher now real, the handler list, ordering, failure semantics),
  `docs/architecture/state-machines/task-status.md` (choreography table: activity column filled for every event; G4 updated: activity
  side closed, agent-run side still open for 3.7), `docs/domain/rule-coverage.md` rows if it tracks activity, ADR 0089,
  `docs/orchestration/attachments-activity/ws1-report.md`.

NOT yours: `Domain.Contracts/**` (WS0, merged: request changes), attachment/link services, controllers, read stores (WS2),
`web/**` (WS3), `DemoDataSeeder.cs` (lead, C14), DI files (handlers need no DI line: the scan registers them; if they do, request it).

## Work

1. **Handlers (A4).** For each of TaskCreated, TaskStatusChanged, TaskAssigned, TaskReassigned, TaskBlocked, TaskUnblocked,
   CommentAdded, CommentEdited, TaskDetailsEdited, AttachmentAdded, TaskLinkAdded, TaskLinkRemoved: one `internal sealed` (or
   public if the scan needs it) class `<Event>ActivityHandler : IDomainEventHandler<TEvent>` that builds the `data` JSON exactly as
   `activity.md` says, calls `ActivityEntry.Create(taskId, event actor, type, data, tokenUsage: null, event.OccurredAt)` and adds it
   through `IActivityEntryRepository.AddAsync`; a failed `Create` returns that failure (the dispatcher logs and ignores it). Map
   TaskStatusChanged -> `StatusChanged` (with `score` when the event carries one), TaskAssigned -> `Assigned`, etc. No handler raises
   events, loads more than it needs, or writes anything but the one entry (idempotent per event instance, A2).
2. **Keys and labels (C13).** TaskCreated stores the task key (`<ProjectKey>-<Number>`, the event has ProjectId and Number: load the
   project key with the existing repository). Link handlers store `targetKey` from the source project's key + the target task's
   number (same project, A6), loaded with the existing repositories; unresolvable -> omit `targetKey`, still write. Status names as
   the enum names (`Backlog`, `ToDo`, ...). Assignee/actor shape as activity.md says. Never store comment bodies, descriptions, block
   reasons if activity.md says so, file contents, passwords or tokens.
3. **Tests (A10).** Per handler: entry type, actor, `OccurredAt` = event time, `TokenUsage` null, `data` parsed back with
   `JsonDocument` has exactly the documented properties and `v = 1`, no sensitive text (feed events whose surrounding task has a
   distinctive description/comment body and assert the JSON does not contain them). One test that every event type listed in A4 has
   exactly one handler in the Domain.Impl assembly (scan with WS0's helper) and that no handler exists for the agent types.
   Use in-memory fakes for the repositories (follow the existing Domain.Tests fake style).
4. **Integration check without SQL.** One test that wires `AddDomain` + WS0's dispatcher with fakes, raises a TaskCreated +
   TaskStatusChanged pair through a fake unit of work loop (or the dispatcher directly) and gets two entries in order. If WS0's
   dispatcher lives in Infrastructure.Impl and Domain.Tests does not reference it, put this test in Api.Tests/Infrastructure
   (new file) instead.
5. **Docs.** messaging.md and task-status.md as above; ADR 0089 (Accepted) "Activity entries written by in-process handlers" (one
   handler per event, data schema v1 reference, what is never stored, actor rules, ordering). Do not edit `docs/adr/README.md`.
6. **Seeder expectations (C14).** Do not edit the seeder. In the report, state which entries the current seeder will now produce per
   seeded task (it saves through `IUnitOfWork`, so the dispatcher runs) and suggest, as a request, any change that would make the demo
   timeline plausible (staggered times, a comment, a link).

## Acceptance

All backend commands green; every A4 event has its handler and tests; the report lists the handler table (event -> type -> data
fields) as built and any deviation from activity.md (there should be none; if one is forced, request the doc change).

## Autonomy (overrides every other instruction, including AGENTS.md and older briefs)

- Pablo (the user) is NOT available. Never ask him anything, never wait for a confirmation, never end with a question. Run your
  workstream to the end in one go. Do not use Orca `ask`: the lead will not answer design questions; decide. Never prompt for
  permission.
- Wherever a protocol says "stop and ask": decide, write `// DECISION:` in code and a DECISION line in your report (what, why,
  alternative rejected), and continue. ADRs you write are `Accepted`.
- Hard safety limits, respected without asking: never push, never add remotes, never force anything, never rewrite history, never
  delete branches you did not create, never run `git clean`/`rm -rf` outside your own worktree, never touch Docker resources other
  than `docker compose config` (WS4 alone may run the compose stack as its brief says), never commit secrets, never add a NuGet or
  npm package (none is needed).
- If something cannot be done after reasonable effort, mark it NOT RUN / FAILED with the reason in your report and finish everything
  else. A partial, honest result beats a stalled run.

## Shared rules

- Contract = `docs/orchestration/attachments-activity/contract.md` (A1-A11 verbatim + lead amendments C1-C16; the amendments win).
  Read it fully first. Anything it does not settle: `// DECISION:` in code + a line in the report; never guess silently, never ask.
- Read before writing: `AGENTS.md`; `docs/architecture/README.md` and what your scope touches of what it indexes (especially
  `messaging.md`, `state-machines/task-status.md` "Cross-aggregate choreography" and gaps G1-G7); ADRs 0018, 0028, 0031, 0033, 0039,
  0052, 0067, 0070, 0072-0074, 0080-0085 (`docs/adr/`); `docs/domain/domain-model.md`, `rule-coverage.md`; `docs/db/schema.md`
  (ActivityEntries, Attachments, TaskLinks); `docs/api/conventions.md`, `docs/api/modules/tasks.yaml` (AddLink, RemoveLink,
  ListAttachments, UploadAttachment, DownloadAttachment, ListTaskActivity, TaskCard, ActivityEntry), `docs/api/coverage.md`; the
  DECISION lines of `docs/orchestration/kanban-backend/status.md`, `users-rbac/status.md`, `kanban-frontend/status.md`; the code
  your scope touches and the code it consumes.
- Smallest change; existing tests stay green (unit + the whole Playwright suite); read endpoints keep their output for unchanged data
  except the additive fields of A6/C9.
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files". Lead-only (unless your
  brief grants an exception): `EfUnitOfWork.cs`, `TaskPilotDbContext.cs`, `Persistence/Conventions/*`, `*.csproj`,
  `Directory.*.props`, `packages.lock.json`, migrations, `db/init/*`, `Program.cs` and DI files, `docs/adr/README.md`,
  `docs/architecture/README.md`, `docs/api/**` after WS0 (later contract changes are requested; the lead edits, re-bundles and
  regenerates the fixture), `DemoDataSeeder.cs`, `web/package.json` + lockfile, `web/next.config.ts`, `web/playwright.config.ts`,
  `web/src/app/globals.css` `@theme` (token additions are requested with value and reason), `.github/workflows/ci.yml`.
- Commands that must pass in your worktree: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress),
  `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release`; from `web/` (run `npm ci` first if
  `node_modules` is missing) `npm run lint`, `npm run typecheck`, `npm run build`, plus a grep of the web files you touched for raw
  colours (`#[0-9a-fA-F]{3,8}`, `rgb(`, `hsl(`) and arbitrary Tailwind values (`-\[`) with zero hits.
- Git: AGENTS.md rules. Write every commit message with the globally installed `caveman-commit` skill; no agent attribution, no
  `Co-Authored-By` trailer; use the configured git identity. Commit on your worktree's branch only, never push. Small, logical
  commits.
- Report: your final message AND `docs/orchestration/attachments-activity/ws<N>-report.md` (committed) with the sections Summary -
  Files - Decisions implemented (A-ids / C-ids) - Tests added - Verification (each command, result) - DECISION items - Requests for
  changes outside owned files. Name your branch and last commit in it. Then report completion to Orca (`worker_done`) as your
  dispatch preamble describes.
