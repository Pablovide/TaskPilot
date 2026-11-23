# WS0 - Foundation: dispatcher, events, storage port, contract (agent: Claude Code)

Task 3.4 of TaskPilot ("Attachments and activity history"). You build what WS1 (activity handlers), WS2 (attachments and links
backend) and WS3 (web) consume in parallel right after you: a real in-process domain event dispatcher, the missing domain events and
actor parameters, the ActivityType additions and new error codes, the attachment storage port + local file adapter + configuration +
compose volume, every contract change of the task, and the activity data schema document. You implement no handler, no service, no
controller action and no screen. Work in the worktree Orca gave you (branched from `feat/attachments-activity`).

## You OWN (exclusive)

- `src/TaskPilot.Domain.Contracts/**` (events, `TaskItem`, `Attachment`, `ActivityType`, `TaskErrors`, `IDomainEventHandler`, the new
  `IAttachmentStorage` port and its small result/record types).
- In `src/TaskPilot.Domain.Impl/`: `DomainServiceCollectionExtensions.cs` (handler scanning) and a new
  `Common/Messaging/DomainEventHandlerRegistration.cs` (or similar) helper; in `Tasks/Commands/TaskCommands.cs` and
  `CommentCommands.cs` ONLY the call sites the C2 signature changes force (pass `user.Actor` / the right actor; no behaviour change).
- In `src/TaskPilot.Infrastructure.Impl/`: the new dispatcher (replaces `Persistence/NoOpDomainEventDispatcher.cs`, delete it),
  `Attachments/LocalFileAttachmentStorage.cs` + `Attachments/AttachmentOptions.cs` (or similar), `InfrastructureServiceCollectionExtensions.cs`,
  `EfUnitOfWork.cs` only if the swap needs it (it should not), `Seeding/DemoDataSeeder.cs` ONLY the `task.Assign(...)` call (C2).
- `src/TaskPilot.Api/appsettings*.json` (Attachments section), `src/TaskPilot.Api/Program.cs` only if options binding needs it,
  `src/TaskPilot.Api/Dockerfile` (attachments directory ownership), `src/TaskPilot.Worker/**` only if the Worker needs a wiring line.
- `docker-compose.yml` (named volume `attachments`, mounted only in `api`, `Attachments__RootPath` env), `.env.example`.
- Tests: `src/TaskPilot.Domain.Tests/**` for everything above in Domain.Contracts / Domain.Impl; `src/TaskPilot.Api.Tests/Infrastructure/**`
  for the dispatcher and `LocalFileAttachmentStorage` (new test files); fix existing tests broken by the signature changes.
- `docs/api/**` (tasks.yaml, components, conventions.md error table, dist bundle) and `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`.
- `docs/domain/activity.md` (new), `docs/dev/running-locally.md` (attachments volume section), ADRs 0086-0088,
  `docs/orchestration/attachments-activity/ws0-report.md`.

NOT yours: activity handlers (`Domain.Impl/Tasks/Activity/**`, WS1), attachment/link services, controllers, DTOs, read stores, read
models (WS2), `web/**` (WS3/WS4), migrations and `db/init/*` (lead, C6), `docs/adr/README.md`, `docs/architecture/**` (WS1 edits
messaging.md and task-status.md; the lead edits overview.md).

## Work

1. **Dispatcher (A2, C4).** Change `IDomainEventHandler<T>.HandleAsync` to return `Task<Result>`. Add the in-process dispatcher in
   Infrastructure.Impl: for each event (in the order received), resolve `IEnumerable<IDomainEventHandler<TRuntimeType>>` from the
   CURRENT scope (inject `IServiceProvider`, scoped registration), await each in registration order; failed Result -> `ILogger`
   Warning with event type, handler type, error code (no payload) and continue; exception -> propagate (EfUnitOfWork then saves
   nothing; check that and test it with a fake). Cache the closed generic types / invoke delegates per event type (no reflection per
   call beyond the first). Register it as `IDomainEventDispatcher` (scoped) in AddInfrastructure, replacing the NoOp TryAdd.
   `// DECISION:` idempotency: the EfUnitOfWork loop never dispatches the same instance twice (reference set); handlers add new
   entries only and must not re-raise the event they handle. The Worker calls AddDomain + AddInfrastructure already: verify, record.
2. **Handler registration (A2).** A small reflection helper in Domain.Impl that scans the Domain.Impl assembly for non-abstract
   classes implementing `IDomainEventHandler<>` and registers each closed interface as scoped, in a deterministic order (full type
   name, ordinal), called from `AddDomain`. Unit test with test handlers in a test assembly (the helper takes an `Assembly`
   parameter so tests can scan their own): resolution by runtime type, order, an abstract/generic-open type ignored, a class
   implementing two handler interfaces registered for both. Today there are zero handlers in Domain.Impl: the scan finds none (WS1
   adds them).
3. **Events and actors (A3, C2, C3, C5).** Apply the C2 signatures and the C5 events exactly. `Attachment.Create` takes the id (C3).
   Raise: `TaskAssigned` in `Assign`; `TaskDetailsEdited` in `EditDetails` only when a trimmed value changes (flags per field);
   `CommentEdited` in `EditComment` only when the trimmed body changes (identical body: success, no event, `UpdatedAt` behaviour as
   today: decide and record); `AttachmentAdded` in `AddAttachment`; `TaskLinkAdded`/`TaskLinkRemoved`; `TaskStatusChanged.Score` set
   by `PromoteManually`/`PromoteToToDo`. `Move` raises nothing. Update the comments that say "no event is raised" (EditDetails, Assign
   DECISION). Domain.Tests: each event raised exactly once on success with the right payload, never on a failure or a no-op;
   existing tests updated to the new signatures.
4. **ActivityType and errors (C6, C7).** Append `DetailsEdited = 10, CommentEdited = 11, AttachmentAdded = 12, LinkAdded = 13,
   LinkRemoved = 14` (explicit integers); a test asserts every member's integer (0-14). Add `Tasks.AttachmentNotFound`,
   `Tasks.AttachmentContentMissing`, `Tasks.LinkTargetInvalid` to `TaskErrors` with one test each (code, kind), following the existing
   TaskErrorsTests style. The model change makes `CK_ActivityEntries_Type` stale: do NOT write a migration (lead, C6); if a test that
   compares the EF model with the snapshot fails only because of this, mark it in the report (the lead's migration fixes it) and
   leave it failing rather than suppressing it.
5. **Storage port and adapter (A5, C12).** `IAttachmentStorage` in Domain.Contracts (namespace next to the task items or
   `Common/Storage`, your call): `Task<StoredAttachment> SaveAsync(ProjectId, TaskItemId, AttachmentId, Stream content, long maxBytes,
   CancellationToken)` returning the storage key and the bytes written (throw or return a typed failure when the stream exceeds
   `maxBytes`: decide and document; WS2 maps it to 413), `Task<Stream?> OpenReadAsync(string storageKey, CancellationToken)` (null
   when missing), `Task DeleteAsync(string storageKey, CancellationToken)` (compensation only, idempotent). The key is built ONLY from
   the three ids (`{projectId}/{taskId}/{attachmentId}`, lowercase "D" Guid format); the adapter rejects any key that does not match
   that exact pattern (no `..`, no rooted paths, no separators other than `/`) and resolves the full path under the root with a final
   "is inside root" check. Writes go to a temp file in the same directory then move into place (no half file under the final key).
   `AttachmentOptions { RootPath, MaxSizeBytes = 10485760 }` bound from `Attachments`; default root: `/var/lib/taskpilot/attachments`
   in containers (compose env), a folder under `Path.GetTempPath()` in Development (appsettings.Development.json or code default:
   decide). Tests against a temp directory: write/read/delete, missing key -> null, size cap, malformed and traversal keys refused,
   delete twice is fine.
6. **Compose and image.** Named volume `attachments` mounted at `/var/lib/taskpilot/attachments` in `api` only; `Attachments__RootPath`
   in its environment; the Dockerfile creates that directory and gives it to `$APP_UID` before `USER $APP_UID` (a named volume
   inherits the image directory's ownership on first mount). `.env.example` documents it (commented, the default works);
   `docs/dev/running-locally.md` says where files live and how to wipe them (`docker compose down -v` or removing only the volume).
   `docker compose config` must pass.
7. **Contract (A9, C7-C10).** In `docs/api/modules/tasks.yaml` and `components/common.yaml` as needed: ActivityType enum + 5 values;
   ActivityEntry.data description -> "compact JSON text, schema per type in docs/domain/activity.md" (still `type: string`, C8);
   TaskLink + `targetKey`, `targetTitle`, `targetStatus`; new `IncomingTaskLink` and `Task.linkedFrom`; TaskCard `linkCount`,
   `blockedByOpen`; UploadAttachment 409 and its description (limits, compensation, no allow-list, always a download); AddLink 400
   `Tasks.LinkTargetInvalid` (replace the old 404 wording) and 409 archived; DownloadAttachment headers (`filename*=UTF-8''`, fallback
   `filename`, `X-Content-Type-Options: nosniff`, Content-Length) and both 404 codes, no Range; ListTaskActivity description: drop the
   "Assigned has no producing event" DECISION, newest first tie-break by id; examples updated for every changed schema (examples must
   validate). Remove the "Domain changes requested" lines this task settles ONLY from tasks.yaml descriptions; `coverage.md` is the
   lead's. Conventions error table: rows for the three new codes and the 413 mapping. Re-bundle exactly as the previous tasks did
   (read `docs/api/README.md` for the redocly commands), lint 0 errors 0 warnings, regenerate the Api.Tests fixture the same way as
   before (find the command in README or the previous status.md files). The parity test and every Api test must stay green.
8. **Activity schema doc (A4).** `docs/domain/activity.md`: purpose, the serializer rules (camelCase, no indentation, `v: 1`, never
   sensitive text), then ONE table row per ActivityType 0-14 with its fields and an example `data`. Fix the field lists now (WS1
   implements them verbatim, WS3 parses them): at least `TaskCreated {v, key}`, `StatusChanged {v, from, to, score?}`,
   `Assigned {v, assignee: {kind, id?}}` (display names are resolved at read time, never stored? decide: storing a short display name
   snapshot is allowed by A4 as a "short label"; pick one and state it), `Reassigned {v, from, to}`, `Blocked {v}` (the reason is
   free text written by a human: decide whether it counts as sensitive; default: NOT stored, the task shows the current reason),
   `Unblocked {v}`, `CommentAdded {v, commentId, replyTo?}`, `CommentEdited {v, commentId}`, `DetailsEdited {v, fields: ["title",
   "description"]}`, `AttachmentAdded {v, attachmentId, fileName, sizeBytes}`, `LinkAdded/LinkRemoved {v, linkId, targetTaskId,
   targetKey?, linkType}`; agent types 7-9 "reserved for 3.6/3.7". Mark the doc as binding for WS1 and WS3.
9. **ADRs (Accepted).** 0086 in-process domain event dispatching (same transaction, registration order, Result failures logged,
   exceptions abort, assembly scan); 0087 attachment storage (port, local file adapter, key format, volume, limits, streaming,
   compensation, always-download); 0088 activity data schema v1 (or "0088 unused" in the report if 0086 covers it). Do not edit
   `docs/adr/README.md`.

## Acceptance

All commands green (except a model-snapshot test that fails only because of C6, if one exists, reported); redocly lint 0/0 and the
bundle committed; fixture regenerated; `docker compose config` passes; the report contains an **API for WS1/WS2/WS3** section with
every new/changed signature (events, TaskItem methods, port, options, handler interface, registration helper), the exact contract
field names and the activity.md table. That section is binding for the next three workstreams.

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
