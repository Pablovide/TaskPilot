# Task 3.4 contract - Attachments and activity history (task timeline)

Section 2 of the lead prompt, verbatim (A1-A11), followed by the lead amendments C1-C16 written in phase 1 after reading the code.
Where an amendment and A disagree, the amendment wins (it only settles what A leaves open or what the code forces).

## Fixed decisions (A1-A11, verbatim)

```
A1  Scope (stub -> real): UploadAttachment, ListAttachments, DownloadAttachment, AddLink,
    RemoveLink; ListTaskActivity already answers and now returns real entries. In-process domain
    event dispatching becomes real (A2). Not built: attachment deletion or replacement, link
    editing (remove + add instead), activity for non-task events (users, teams, projects),
    backfilling activity for rows that existed before this task (the demo seeder writes its own
    entries, A4), notifications, real-time push (Should, phase 4).
A2  Event dispatcher. Replace NoOpDomainEventDispatcher with an in-process dispatcher in
    Infrastructure.Impl that resolves every IDomainEventHandler<TEvent> registered for the
    event's runtime type from the current DI scope and awaits them in a deterministic order
    (registration order). It runs inside EfUnitOfWork's existing dispatch loop, so handler writes
    commit in the same SaveChanges as the aggregate (ADR 0018/0028). A handler failure that is a
    business Result failure is logged and ignored (ADR 0018); an exception aborts the whole unit of
    work (nothing is saved). Handlers must be idempotent within a unit of work (the loop already
    never dispatches the same event instance twice; record the DECISION). Register handlers by
    assembly scanning of Domain.Impl in AddDomain (no new package; a small reflection helper with a
    unit test). The Worker uses the same dispatcher.
A3  Missing events (domain changes, with unit tests). Add, following the existing event style:
    `TaskAssigned` (first assignment, closes gap G4 for the activity side only: no handler queues
    agent runs in this task), `TaskDetailsEdited` (names of the changed fields only: Title and/or
    Description, never their contents), `CommentEdited`, `AttachmentAdded` (attachment id, file
    name, size), `TaskLinkAdded` (link id, target task id, type), `TaskLinkRemoved` (same).
    `TaskItem.Move` inside a column raises nothing (noise). PromoteManually keeps raising
    TaskStatusChanged; the score is part of the StatusChanged payload when the move set it.
A4  Activity entries. One handler class per event in Domain.Impl/Tasks/Activity/ writes one
    ActivityEntry through IActivityEntryRepository: TaskCreated, TaskStatusChanged, TaskAssigned,
    TaskReassigned, TaskBlocked, TaskUnblocked, CommentAdded, CommentEdited, TaskDetailsEdited,
    AttachmentAdded, TaskLinkAdded, TaskLinkRemoved. Extend ActivityType by APPENDING values
    (existing integer values unchanged: DetailsEdited, CommentEdited, AttachmentAdded, LinkAdded,
    LinkRemoved); the agent types (RefinementEvaluated, AgentRunStarted, AgentRunFinished) stay
    reserved for 3.6/3.7. `Data` is a compact JSON object with a `v: 1` field and a documented
    schema per type (docs/domain/activity.md: one table row per type with its fields and an
    example), serialized with System.Text.Json source generation or explicit options (camelCase, no
    indentation), never containing comment bodies, descriptions, passwords, file contents or
    tokens; ids and short labels (status names, score, file name, link type, the other task's key
    TP-n) are allowed. The actor is the event's actor; TokenUsage stays null for human actions.
    A comment entry links to the comment id so the UI can scroll to it. The demo seeder writes
    plausible entries for the seeded tasks through the same handlers or the same factory.
    Ordering of ListTaskActivity: newest first as the contract says, tie-break by id.
A5  Attachments.
    - Port `IAttachmentStorage` in Domain.Contracts (save a stream -> storage key, open read
      stream by key, delete by key for compensation only), adapter `LocalFileAttachmentStorage` in
      Infrastructure.Impl writing under a configured root (`Attachments__RootPath`, default
      /var/lib/taskpilot/attachments in containers, a temp folder in Development). Storage key =
      `<projectId>/<taskId>/<attachmentId>` with no user-supplied path segment; the original file
      name is metadata only. The root is a named compose volume `attachments` mounted only in the
      api service (non-root user can write: fix ownership in the Dockerfile), documented in
      .env.example and running-locally.md.
    - Upload (multipart/form-data, one `file` part, ProjectAccess through the guard, no If-Match:
      append-only, ADR 0039): reject bodies over 10 MiB with 413 before buffering
      ([RequestSizeLimit] + multipart body length limit + Kestrel, consistent with the contract's
      x-max-size-bytes); stream to storage, then TaskItem.AddAttachment with `maxSizeBytes` from
      configuration (same 10 MiB), then save. If the save fails after the file was stored, delete
      the stored file (compensation) and return the error; if the domain refuses, delete it too.
      File name sanitised for display (strip path parts, control characters; max 255) but stored
      as given otherwise; content type from the part, defaulting to application/octet-stream; no
      type allow-list (DECISION recorded: files are always served as downloads, A5 last bullet).
      Archived project -> Projects.Archived as every write. Response 201 + Location + AttachmentDto.
    - List: oldest first, as the contract says, with uploader display name.
    - Download: guard check, stream with `Content-Disposition: attachment; filename*=UTF-8''...`
      (RFC 6266/5987, safe fallback filename), stored content type,
      `X-Content-Type-Options: nosniff`, Content-Length; never inline. Missing file on disk while
      the row exists -> 404 problem with a dedicated code (`Tasks.AttachmentContentMissing`) and a
      warning log. Range requests not supported (DECISION).
    - Errors as the contract: 400 Tasks.AttachmentInvalid, 404, 413 (Tasks.AttachmentTooLarge
      mapped to 413 as tasks.yaml says), 409 archived.
A6  Links.
    - AddLink: guard on the source task; the target must exist, be visible to the caller AND
      belong to the same project (Tasks.LinkTargetInvalid, 400; the domain does not check it,
      A-11.9); self-link and duplicate as the domain says; If-Match as the contract declares for
      AddLink/RemoveLink (ADR 0039: RemoveLink requires it, AddLink does not); 201 + TaskLinkDto.
      RemoveLink: Tasks.LinkNotFound 404. Links are directional as stored; GetTask keeps returning
      the task's own links, and additionally returns incoming links (`linkedFrom`: other tasks
      that link to this one, with type and key) if the contract lacks them: add the field to the
      contract (A9) so "blocked by TP-3" can be shown without a second request.
    - Done tasks: links can still be added and removed (DECISION; they are metadata).
    - Board card: TaskCard read model and DTO gain `linkCount` (outgoing + incoming) and
      `blockedByOpen` (number of incoming `Blocks` links whose source task is not Done); computed
      in the board query in one round trip (no N+1). Add the fields to the contract.
    - Links never change task status or the blocked flag (the blocked flag stays a manual human
      decision, ADR 0017); they are informative.
A7  Web: task detail (Figma 2:257 for layout and copy).
    - Links section: list grouped by type ("Blocks", "Depends on", "Relates to", "Blocked by",
      "Depended on by" for incoming), each entry shows key + title + status Badge and links to the
      task; "+ Link task" enabled: dialog with a task search over the same project's board data
      (key or title, keyboard operable list), a link-type select, Add; remove with a small
      confirmation. Mutations invalidate task, board and activity queries.
    - Attachments section: list (file name, size human-readable, uploader, date) with a download
      link per file (same-origin `/api/v1/...` through the Next proxy; the access token is sent:
      fetch as blob with the shared request wrapper and save via an object URL, because a plain
      <a href> would not carry the bearer token); "+ Upload" enabled: file input (also drag a file
      onto the section, plain HTML drag events, not dnd-kit), client-side size check against 10 MiB
      with the same message as the server, upload progress if achievable with fetch streams or
      XHR (XHR is fine, keep it in lib/api), errors via toProblemView.
    - Activity timeline: render every ActivityType with an Avatar for the actor (agent violet as
      always), a sentence built from `data` (e.g. "moved TP-12 from ToDo to Doing", "set score 5 and
      moved to ToDo", "uploaded design.pdf (240 KB)", "linked TP-3 (blocks)", "edited the title"),
      relative time with the absolute time in a title/tooltip, newest first, and a token-usage
      chip when TokenUsage is present (used from 3.6 on). Unknown future types render a generic
      line, never crash. All parsing of `data` lives in one module (web/src/lib/activity.ts) with
      logic tests.
    - Every existing write hook from 3.3 also invalidates the activity query of the task (check;
      add where missing).
A8  Web: board card. TaskCard shows a link indicator in its footer (icon + count) when linkCount >
    0 and a "Blocked by n" text tag when blockedByOpen > 0, using tokens and the existing Badge;
    colour is never the only carrier. If Figma 8:292/15:293 has no slot for it, add it with a
    DECISION and a docs/design/components.md row ("code-only addition").
A9  Contract and errors. Every new field, enum value (ActivityType additions, linkedFrom,
    linkCount, blockedByOpen) and error code goes into docs/api (tasks.yaml + components),
    re-bundled, lint 0/0, the Api.Tests JSON fixture regenerated, the authorization parity test
    green (all five operations are ProjectAccess and must be guard-covered), runtime-vs-contract
    parity 64/64 with no differences, conventions error table rows, unit tests per new error.
    coverage.md implementation status updated (expected 44/64) and the "Domain changes
    requested" list pruned (TaskErrors.AttachmentNotFound, G4 activity side). Remove `501` from
    the ProducesResponseType of the implemented operations. The R12 gap (model name and cost on
    ActivityEntry) is NOT closed here: it moves to task 3.5 (the AI layer knows models and prices);
    record it.
A10 Tests (no new packages; SQL Server integration tests remain task 3.8).
    - Domain.Tests: the new events are raised exactly when the state changes (not on no-ops or
      failures), ActivityType values unchanged for existing members (assert the integers).
    - Domain.Impl unit tests: one per activity handler (entry type, actor, data JSON shape, no
      sensitive content), the dispatcher helper (resolution by runtime type, order, business
      failure ignored, exception propagates), attachment service (413/400/404/archived,
      compensation on save failure and on domain refusal, storage key format), link service
      (cross-project target refused, invisible target 404-style, duplicate, self, remove).
    - Api.Tests: Content-Disposition encoding (non-ASCII, quotes, path parts), nosniff, the 413
      mapping, multipart binding.
    - Infrastructure: LocalFileAttachmentStorage against a temp directory (write, read, delete,
      path traversal impossible by construction).
    - web/e2e/logic.spec.ts: activity sentences for every type and for an unknown type, size
      formatting.
    - API E2E (web/e2e/api-attachments-links.spec.ts): upload -> list -> download bytes equal and
      headers right; 10 MiB + 1 byte -> 413; empty file -> 400; member without access -> 404 on
      all five; archived project -> 409 on upload/link; link same project ok, other project
      400, self 400, duplicate 409, remove 404 twice; stale If-Match on RemoveLink -> 412; every
      write in 3.1/3.4 produces the expected activity entry (create, edit, move, promote with
      score, assign, reassign, block, unblock, comment, edit comment, upload, link, unlink) in
      order; activity data never contains the comment body or description text.
    - UI E2E (web/e2e/task-attachments-links.spec.ts): upload through the input, download
      starts with the right file name, link two tasks and see both directions plus the card
      indicator and "Blocked by 1" on the board, remove the link, timeline shows the new lines.
    - Screenshots 1440x900 to docs/orchestration/attachments-activity/screens/: task detail with
      links, attachments and a rich timeline; link dialog; board with link indicators. Existing
      suite stays green; screens.spec.ts updated only where these sections legitimately changed.
A11 Docs. docs/domain/activity.md (A4 schema), messaging.md (dispatcher now real, handler list),
    task-status.md choreography table (activity column filled, G4 updated), auth.md not touched,
    docs/dev/running-locally.md (attachments volume, how to wipe it), docs/db/schema.md only if
    the schema changes (it should not: ActivityEntries, Attachments and TaskLinks exist; verify
    the ActivityEntries.Data column length fits A4 and record).
```

## Lead amendments (C1-C16, phase 1)

C1  Figma. The Figma MCP exposes only `authenticate` / `complete_authentication` in this session (not signed in, as 3.3 N2);
    signing in needs Pablo's browser. Every Figma step is NOT RUN: use `docs/design/figma/*.png` (15:293 and 2:45 exist; 2:257 does
    not), `docs/ui-design-system.md`, `docs/design/components.md` and the existing screens. If a worker finds the Figma tools callable,
    it loads `figma:figma-design-to-code` first and uses file `FdNbFTbitQzgb2yh0j5qzQ`.

C2  Actors on the commands (A3/A4 need "the event's actor"). WS0 changes these TaskItem signatures and updates every caller so the
    build stays green (TaskCommands, the DemoDataSeeder `Assign` call, tests):
    `EditDetails(string? title, string? description, Actor by, DateTimeOffset now)`,
    `Assign(Actor assignee, Actor by, DateTimeOffset now)`,
    `AddLink(TaskItemId target, Actor by, DateTimeOffset now, LinkType linkType = LinkType.RelatesTo)`,
    `RemoveLink(TaskLinkId linkId, Actor by, DateTimeOffset now)`,
    `AddAttachment(AttachmentId id, string? fileName, string? contentType, long sizeBytes, long maxSizeBytes, string? storageKey,
    UserId uploadedBy, DateTimeOffset now)` (the event actor is `Actor.Human(uploadedBy)`).

C3  Attachment id first. The storage key `<projectId>/<taskId>/<attachmentId>` must exist before AddAttachment runs (A5: stream to
    storage, then AddAttachment), so the service generates `AttachmentId.New()`, stores the file under that key and passes the same id
    to `AddAttachment` (C2). `Attachment.Create` takes the id. A duplicate id on the task is impossible by construction (new Guid).

C4  Handler result. `IDomainEventHandler<T>.HandleAsync` returns `Task<Result>` (there is no implementation yet, so the change is free):
    a failed Result is the "business failure, logged and ignored" of A2; an exception propagates and the unit of work saves nothing.
    The dispatcher logs a failure at Warning with the event type, handler type and error code (never the event payload).

C5  Event payloads (Domain.Contracts, record style of the existing events, Actor + OccurredAt last as today):
    - `TaskStatusChanged` gains a trailing optional `Score? Score = null`, set by `PromoteManually` and `PromoteToToDo` (the moves that
      set the score); every other transition leaves it null.
    - `TaskAssigned(TaskItemId, Actor Assignee, Actor By, DateTimeOffset OccurredAt)`.
    - `TaskDetailsEdited(TaskItemId, bool TitleChanged, bool DescriptionChanged, Actor By, DateTimeOffset OccurredAt)`; raised only
      when at least one of the two values actually changes after trimming (an edit to identical text raises nothing; it is still a
      successful write).
    - `CommentEdited(TaskItemId, CommentId, Actor Editor, DateTimeOffset OccurredAt)`; raised only when the trimmed body differs.
    - `AttachmentAdded(TaskItemId, AttachmentId, string FileName, long SizeBytes, Actor By, DateTimeOffset OccurredAt)`.
    - `TaskLinkAdded` / `TaskLinkRemoved(TaskItemId, TaskLinkId, TaskItemId TargetTaskId, LinkType LinkType, Actor By,
      DateTimeOffset OccurredAt)`.

C6  ActivityType appended values, exact integers: `DetailsEdited = 10`, `CommentEdited = 11`, `AttachmentAdded = 12`,
    `LinkAdded = 13`, `LinkRemoved = 14`. 0-9 unchanged (asserted by a test). The contract enum gets the same names in the same order.
    Verified in phase 1: `CK_ActivityEntries_Type CHECK ([Type] IN (0..9))` exists (db/init/010-schema.sql:239, generated from the
    enum by the persistence conventions), so 10-14 is a schema change: the LEAD adds the migration and regenerates
    `db/init/010-schema.sql` in phase 2 (A11 "only if the schema changes" applies; schema.md updated). WS0 does not write the
    migration; if a pending-model-changes test fails in its worktree because of the enum, it reports that as expected, not a defect.

C7  Error codes (TaskErrors, Domain.Contracts, one unit test each, conventions error table rows, contract descriptions):
    `Tasks.AttachmentNotFound` (NotFound, 404: the attachment id is not on this task), `Tasks.AttachmentContentMissing` (NotFound,
    404: row exists, file missing), `Tasks.LinkTargetInvalid` (Validation, 400). Missing, invisible and other-project targets all
    answer the SAME `Tasks.LinkTargetInvalid` body (no enumeration); that is the "404-style" of A10: indistinguishable from a target
    that does not exist. A task the caller cannot see as SOURCE is 404 `Tasks.NotFound` through the guard, as every write.

C8  `ActivityEntry.data` stays `type: string` on the wire (it holds the compact JSON text of A4), so existing clients and the DTO do
    not change shape; the contract description points to `docs/domain/activity.md` for the per-type schema. Rejected: `type: object`
    (breaking change of a shipped field, and the client would still need per-type parsing).

C9  Links on the wire (additive, A6). `TaskLink` gains `targetKey`, `targetTitle`, `targetStatus` (so the detail page shows key +
    title + status Badge without N requests; the AddLink 201 body has them too). `Task` gains `linkedFrom: IncomingTaskLink[]` with
    `IncomingTaskLink { id (the link id), sourceTaskId, sourceKey, sourceTitle, sourceStatus, linkType }`. `TaskCard` gains
    `linkCount: integer` and `blockedByOpen: integer` (both required, >= 0). Existing fields unchanged.

C10 Contract responses: UploadAttachment and AddLink gain `409` (Projects.Archived; AddLink already has 409 for DuplicateLink);
    AddLink's description replaces the old "application-level 404 for the target" with `Tasks.LinkTargetInvalid` 400;
    DownloadAttachment documents `filename*=UTF-8''...`, `X-Content-Type-Options: nosniff` and the two 404 codes; AddLink and
    RemoveLink gain `412`/`428` only where the contract already declares If-Match (RemoveLink only, ADR 0039: AddLink stays
    append-only). Runtime `ProducesResponseType` must match (WS2), 501 removed from the five actions.

C11 Upload limits (WS2). Request limit = 10 MiB + 64 KiB multipart overhead on the action (`[RequestSizeLimit]` and
    `[RequestFormLimits(MultipartBodyLengthLimit = 10 MiB)]` or a streaming `MultipartReader` with the same limits); a declared
    Content-Length above the request limit is refused before any read; a chunked body that crosses the limit fails mid-read. Every
    path that exceeds a limit (Kestrel `BadHttpRequestException` 413, `InvalidDataException` from the multipart reader, the domain's
    AttachmentTooLarge) answers the same 413 problem `Tasks.AttachmentTooLarge`. Streaming straight to storage (no full buffering in
    memory) is required; IFormFile vs MultipartReader is WS2's call (DECISION), as long as the runtime OpenAPI still shows the
    multipart body (parity) and the Api tests cover binding.

C12 Size and name. `Attachments:MaxSizeBytes` (default 10485760) and `Attachments:RootPath` are bound to an options record in
    Infrastructure (WS0); the Api reads the same options for the request limit. File name sanitising (A5) is a pure helper in
    Domain.Impl owned by WS2.

C13 Handler lookups (WS1). The link handlers write `targetKey` (`<ProjectKey>-<Number>`): the target is in the same project (A6), so
    the key is the source project's key + the target's number, loaded with the existing repositories (no new port unless WS1 needs
    one; then it requests it). A handler that cannot resolve the target (deleted, impossible today) writes the entry without
    `targetKey` (business data never blocks the write).

C14 Seeder (lead-only). With the real dispatcher the seeder's single SaveChanges already produces TaskCreated/StatusChanged/Assigned/
    Blocked entries through the WS1 handlers. The lead reviews the result after WS1 and, if needed, staggers timestamps and adds a few
    demo links/comments (phase 3). WS0 only fixes the `Assign` call signature there (C2).

C15 Query keys (WS3). The activity query key is `["task", taskId, "activity"]`-style from the existing `lib/api` key factory (WS3
    reads what exists and reuses it); every write hook invalidates it.

C16 Next proxy. `next.config.ts` rewrites `/api/:path*` to the Api (no middleware). If WS4 finds the proxy truncates or rejects a
    10 MiB upload or changes the 413, it records it and the lead fixes `next.config.ts` (lead-only) or, failing that, the API E2E calls
    the 413 case against the Api directly and records why.

ADR ranges unchanged (0085 last taken): WS0 0086-0088, WS1 0089, WS2 0090-0091, WS3 0092, WS4 0093.
