# WS2 - Attachments and links backend (agent: Claude Code)

Task 3.4 of TaskPilot. WS0 is merged into `feat/attachments-activity`: the contract (tasks.yaml) already declares every field,
response and error code of this task, `IAttachmentStorage` + `LocalFileAttachmentStorage` + `AttachmentOptions` exist, `TaskItem`
takes actors and a pre-generated `AttachmentId` (C2, C3), the new events and error codes exist. You make the five stub operations
real (UploadAttachment, ListAttachments, DownloadAttachment, AddLink, RemoveLink) and add the additive read fields (`linkedFrom`,
TaskLink target fields, card `linkCount` / `blockedByOpen`). WS1 (activity handlers) and WS3 (web) work in parallel on disjoint files.
Work in the worktree Orca gave you.

First read `docs/orchestration/attachments-activity/ws0-report.md` ("API for WS1/WS2/WS3" is binding).

## You OWN (exclusive)

- `src/TaskPilot.Domain.Impl/Tasks/Commands/` new files: `AttachmentCommands.cs`, `LinkCommands.cs`, their input records, a pure
  `AttachmentFileName` sanitiser (C12); `src/TaskPilot.Domain.Impl/Tasks/Queries/` attachment queries (new file or TaskQueries
  additions); `src/TaskPilot.Domain.Impl/Projects/Access/ProjectAccessCoverage.cs` (add the five operations as `Guard`).
- `src/TaskPilot.Domain.Contracts/Tasks/Queries/**` (read models: TaskCardReadModel `LinkCount`, `BlockedByOpen`; TaskLinkReadModel
  target fields; new IncomingTaskLinkReadModel, AttachmentReadModel; `ITaskReadStore` / `IBoardReadStore` additions). Only this
  folder of Domain.Contracts; anything else there is a request.
- `src/TaskPilot.Infrastructure.Impl/Queries/TaskReadStore.cs`, `BoardReadStore.cs` (and `ProjectVisibility.cs` only if needed).
- `src/TaskPilot.Api/Controllers/Tasks/AttachmentsController.cs`, `LinksController.cs`, `src/TaskPilot.Api/Contracts/Tasks/**` (DTOs,
  mappings), the Api's result/problem mapping only for the 413 code (find where error codes map to statuses).
- DI exception (status M5): you may add your service registrations to `src/TaskPilot.Domain.Impl/DomainServiceCollectionExtensions.cs`
  and upload limit wiring (Kestrel / FormOptions / options) to `src/TaskPilot.Api/Program.cs`. Nothing else in those files.
- Tests: new files under `src/TaskPilot.Domain.Tests/Tasks/Commands/` and `.../Queries/`, `src/TaskPilot.Api.Tests/Http/**` (new
  files), and `src/TaskPilot.Api.Tests/Auth/AuthorizationParityTests.cs` (remove the five from the pending list).
- ADRs 0090-0091, `docs/orchestration/attachments-activity/ws2-report.md`.

NOT yours: `Domain.Contracts` outside `Tasks/Queries` (WS0, merged), `Domain.Impl/Tasks/Activity/**` (WS1), `web/**` (WS3),
`docs/api/**` (lead after WS0: request any contract change, with the exact YAML), seeder, migrations, EfUnitOfWork.

## Work

1. **Attachment service (A5, C3, C11, C12).** `AttachmentCommands.UploadAsync(taskId, fileName, contentType, Stream, declaredLength?,
   user, now)`: guard load (append-only, no If-Match; archived -> Projects.Archived 409; inaccessible -> 404) BEFORE touching storage;
   new `AttachmentId`; `IAttachmentStorage.SaveAsync` with the configured max; then `task.AddAttachment(id, sanitisedName, contentType
   ?? "application/octet-stream", written, maxSizeBytes, key, user id, now)`; domain failure -> delete the stored file, return the
   failure; save through the guard (append-only retry semantics as `RunAppendOnlyAsync`: decide whether a retry re-uses the stored
   file; it must never leave an orphan) ; save failure or exception -> delete the stored file (try/finally style compensation), then
   return/rethrow. Returns the attachment read model (with uploader display name). `ListAsync` oldest first (with uploader display
   name, via a read store query with `ProjectVisibility`, 404 when the task is not visible). `OpenDownloadAsync(taskId, attachmentId)`:
   visibility check through the guard or the visibility filter (record which and set `ProjectAccessCoverage` accordingly), 404
   `Tasks.AttachmentNotFound` when the id is not on the task, `Tasks.AttachmentContentMissing` 404 + Warning log when the file is
   gone, else stream + metadata. Name sanitiser: strip directory parts (both `/` and `\`), control characters, trim, cap 255 (keep
   the extension when cutting), empty after sanitising -> `Tasks.AttachmentInvalid`.
2. **Upload endpoint (A5, C11).** Real action replacing the 501: `[RequestSizeLimit(10 MiB + 64 KiB)]`, multipart limit 10 MiB, one
   `file` part (missing part -> 400 AttachmentInvalid), stream to the service, 201 + Location (the download URL or the list: read
   the contract) + AttachmentDto. Every oversize path -> 413 problem `Tasks.AttachmentTooLarge` (Kestrel `BadHttpRequestException`
   413, `InvalidDataException` from the multipart reader, the storage cap, the domain error). IFormFile vs `MultipartReader`: your
   call (DECISION), but no full in-memory buffer, and the runtime OpenAPI must still describe a multipart body with a `file` part
   (the lead's parity check compares body presence). Read `Attachments:MaxSizeBytes` from the options, never a literal in two places.
3. **Download endpoint (A5).** Stream with the stored content type, `Content-Disposition: attachment; filename="<ascii fallback>";
   filename*=UTF-8''<RFC 5987 percent-encoded>` (use `ContentDispositionHeaderValue` + `SetHttpFileName` or equivalent, never string
   concatenation of the raw name; quotes, CR/LF, `;` and non-ASCII must not break the header), `X-Content-Type-Options: nosniff`,
   `Content-Length`, no `enableRangeProcessing` (DECISION: no Range). List endpoint real. Remove 501 from all five
   `ProducesResponseType`s and declare exactly the statuses tasks.yaml now declares.
4. **Links (A6, C7, C9, C10).** `LinkCommands.AddAsync(taskId, targetTaskId, linkType, user, now)`: guard on source (404 / 409
   archived), target loaded: missing, not visible to the caller, or in another project -> the same `Tasks.LinkTargetInvalid` 400;
   self -> `Tasks.SelfLink`; duplicate -> `Tasks.DuplicateLink` 409; Done source allowed (DECISION A6); append-only (no If-Match),
   201 + TaskLinkDto with target key/title/status. `RemoveAsync(taskId, linkId, expectedVersion, user, now)`: If-Match required
   (412/428 as every If-Match op), `Tasks.LinkNotFound` 404. Links never touch status or the blocked flag.
5. **Reads (A6, C9).** GetTask: `links` with target key/title/status, `linkedFrom` (incoming, same project, visible), both in the
   existing detail query without N+1. Board: `linkCount` (outgoing + incoming) and `blockedByOpen` (incoming `Blocks` whose source is
   not Done) per card, computed in the board query (grouped subqueries / one extra grouped query for the whole board, never one per
   card). ListTaskActivity ordering is already newest first + id: keep it, add a test if none exists.
6. **Coverage and parity.** Add the five operationIds to `ProjectAccessCoverage` (Guard, or VisibilityFilter for the reads if that is
   how they are enforced), remove them from `AuthorizationParityTests`' pending list; the parity test passes.
7. **Tests (A10).** Domain.Tests for the services with fakes: storage key format, 400 / 404 / 409 archived / 413 (each path),
   compensation on domain refusal and on save failure (fake unit of work that fails / throws; assert the fake storage deleted the
   file), sanitiser cases; links: cross-project refused, invisible refused with the same body, missing refused, duplicate, self,
   remove twice -> 404, stale version -> 412. Api.Tests: Content-Disposition encoding (non-ASCII `résumé 2026.pdf`, quotes, CR/LF,
   `../../etc/passwd`), nosniff present, the 413 problem body for an oversized multipart request through `TestServer` or the
   existing HTTP test harness (read what `ConcurrencyHttpTests` uses), multipart binding (missing `file` part -> 400).
8. **ADRs (Accepted).** 0090 attachment upload and download (limits before buffering, streaming, compensation, headers,
   no Range, no allow-list); 0091 task links (same-project rule, no-enumeration error, directionality, linkedFrom, card counts).
   Or "0091 unused". Do not edit `docs/adr/README.md`.

## Acceptance

All backend commands green; the five operations answer for real; `git grep NotImplementedYet src/TaskPilot.Api/Controllers/Tasks`
shows none of the five; the report lists the runtime status codes per operation (for the lead's parity check), every DECISION, and
any contract change you need (exact YAML) under "Requests for changes outside owned files".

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
