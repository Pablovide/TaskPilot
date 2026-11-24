# WS0 report - Foundation (task 3.4)

Branch: `Pablovide/feat-attachments-activity-ws0`. Last code commit before the docs commits: `fcec032`; the final commit is the one that
adds this report (see `git log -1`).

## Summary

The in-process domain event dispatcher is real (replaces the no-op), handlers return `Result`, and `AddDomain` registers handlers by
assembly scan (none exist yet). The missing domain events, the actor parameters (C2), `Attachment.Create(id, ...)`, the score on
`TaskStatusChanged`, `ActivityType` 10-14 and three new task errors are in. The storage port `IAttachmentStorage`, its local file
adapter, the options, the compose volume and the Dockerfile ownership are in. The whole contract change set (tasks.yaml, conventions,
bundle, Api.Tests fixture) and the activity schema document with ADRs 0086-0088 are written. No handler, service, controller action or
screen was written. No model-snapshot test failed because of the new enum values (no such test runs without SQL Server), so there is
nothing to flag for the migration besides the CHECK constraint the lead already knows (C6).

## Files

Domain.Contracts: `Common/Messaging/IDomainEventHandler.cs`, `Common/Storage/{IAttachmentStorage,StoredAttachment,AttachmentStorageKey,AttachmentSizeLimitExceededException}.cs`,
`Tasks/Activity/ActivityType.cs`, `Tasks/TaskErrors.cs`, `Tasks/TaskItems/{TaskItem,Attachment,TaskStatusChanged}.cs`,
new events `TaskAssigned`, `TaskDetailsEdited`, `CommentEdited`, `AttachmentAdded`, `TaskLinkAdded`, `TaskLinkRemoved`.
Domain.Impl: `Common/Messaging/DomainEventHandlerRegistration.cs` (new), `DomainServiceCollectionExtensions.cs`, `Tasks/Commands/TaskCommands.cs` (two call sites, actor only).
Infrastructure.Impl: `Messaging/InProcessDomainEventDispatcher.cs` (new), `Persistence/NoOpDomainEventDispatcher.cs` (deleted),
`Attachments/{AttachmentOptions,LocalFileAttachmentStorage}.cs` (new), `InfrastructureServiceCollectionExtensions.cs`, `Seeding/DemoDataSeeder.cs` (one `Assign` call).
Api: `appsettings.json` (Attachments section), `Dockerfile`. Root: `docker-compose.yml`, `.env.example`.
Docs: `docs/api/{modules/tasks.yaml,conventions.md,dist/openapi.bundled.yaml}`, `docs/domain/activity.md`, `docs/dev/running-locally.md`,
`docs/adr/0086-0088`, this report. Fixture: `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`.
Tests: see below. `EfUnitOfWork.cs`, `Program.cs` and the Worker were not touched (the Worker already calls `AddDomain` and `AddInfrastructure`: verified).

## Decisions implemented

A2, A3, A4 (schema doc), A5 (port, adapter, volume), A9 (contract, errors), A11 (activity.md, running-locally.md) and C2, C3, C4, C5, C6 (enum
only), C7, C8, C9, C10, C12 as written in the contract.

## Tests added

- Domain.Tests: `TaskItemEventsTests` (every event once with its payload; none on failure or no-op; flags per field; score on both
  promotions; `Move` raises nothing), updated Assign/EditDetails tests, `ActivityTypeTests` (integers 0-14, 15 members),
  `TaskErrorsTests` (3 new codes and kinds), every existing test moved to the new signatures.
- Api.Tests/Infrastructure: `InProcessDomainEventDispatcherTests` (runtime type, registration order, order received, business failure
  logged at Warning without payload, exception propagates, no handlers, scope resolution, and `EfUnitOfWork` aborting before any save
  with events kept), `DomainEventHandlerRegistrationTests` (order, two interfaces, scoped, abstract and open generic ignored, empty
  assembly, AddDomain), `LocalFileAttachmentStorageTests` (write/read, exact max, one byte over, empty, missing, delete twice, 16
  malformed/traversal keys on read and delete, options defaults).
  The registration tests live in Api.Tests because Domain.Tests has no `ServiceProvider` (only the DI abstractions package, and no new package is allowed).

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (from `src/`) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1263 passed, Api.Tests 187 passed, 0 failed (includes authorization parity and runtime-vs-contract parity with the regenerated fixture) |
| `npx @redocly/cli@latest lint docs/api/openapi.yaml` | valid, 0 errors, 0 warnings |
| bundle (`bundle docs/api/openapi.yaml -o docs/api/dist/openapi.bundled.yaml`) and JSON fixture (`bundle ... --ext json -o <file>`, copied to `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`) | regenerated, committed |
| `docker compose config` (and with `--env-file .env.example`) | passes; `attachments` volume mounted only in `api`, `Attachments__RootPath` set |
| Playwright / web | NOT RUN: WS0 touches no web file and needs no stack; the lead runs the E2E suite after WS1-WS3 |

## DECISION items

- D1 `IAttachmentStorage.SaveAsync` throws `AttachmentSizeLimitExceededException` (partial data discarded) when the stream passes `maxBytes`; rejected a typed failure result. WS2 maps it to 413 `Tasks.AttachmentTooLarge`.
- D2 `AttachmentStorageKey` (Contracts) builds and validates the key; the adapter rejects every other shape, then re-checks "inside the root".
- D3 Default root: no value in code or appsettings; compose sets `/var/lib/taskpilot/attachments`; when unset the adapter uses `<temp>/taskpilot-attachments` (Development, tests). Rejected a Development appsettings path (OS-specific). `appsettings.json` only sets `MaxSizeBytes`.
- D4 `AttachmentOptions` and the adapter are public in Infrastructure.Impl (namespace `TaskPilot.Infrastructure.Attachments`) so the Api can read the same options. The adapter is registered singleton (stateless); options through `services.Configure<AttachmentOptions>`.
- D5 Dispatcher class is public (no `InternalsVisibleTo` in the repo) so Api.Tests can test it; scoped registration.
- D6 `EditComment` with an identical trimmed body: success, no event, `EditedAt` NOT set (no false "edited" mark), `UpdatedAt` still set (the version check needs the root Modified). Same for `EditDetails` with unchanged text: `UpdatedAt` set, no event.
- D7 `AddAttachment` event actor is `Actor.Human(uploadedBy)` (C2); event `FileName` is the trimmed stored name.
- D8 `RemoveLink` event carries the removed link's target and type (read before removal).
- D9 `TaskStatusChanged.Score` is set only by `PromoteManually` and `PromoteToToDo`.
- D10 Activity `data`: display-name snapshot (`name`) stored for human refs (so "assigned to Ada" needs no extra request); block reason NOT stored; optional fields omitted rather than null; enums by name; `fields` order title, description. See activity.md.
- D11 ADR 0088 is used (not "unused"), because the schema decisions deserve their own record.
- D12 Handler order for one event = ordinal full type name of the handler class (then, for a class with two interfaces, ordinal full name of the event type).
- D13 The `Content-Disposition` header example in tasks.yaml shows both `filename` and `filename*`; the 404 of `DownloadAttachment` keeps the shared `NotFound` response (three codes are named in the description).
- D14 Contract `TaskLink` target fields and `Task.linkedFrom` and `TaskCard.linkCount`/`blockedByOpen` are all REQUIRED in their schemas (the runtime DTOs from WS2 must always send them). The previous 404 wording of AddLink is replaced; `coverage.md` was not touched (lead).

## API for WS1 / WS2 / WS3 (binding)

### Handler interface and dispatcher (WS1)

```csharp
namespace TaskPilot.Domain.Common.Messaging;
public interface IDomainEventHandler<in TDomainEvent> where TDomainEvent : IDomainEvent
{
    Task<Result> HandleAsync(TDomainEvent domainEvent, CancellationToken cancellationToken = default);
}
```

- A handler is a non-abstract, non-generic class in the Domain.Impl assembly, found by the scan, scoped, constructor-injected. A failed
  `Result` is logged and ignored; an exception aborts the unit of work. Write only new entries (`IActivityEntryRepository`), never
  re-raise the handled event, never save (the unit of work saves).
- `AddDomainEventHandlers(this IServiceCollection, Assembly)` in `TaskPilot.Domain.Common.Messaging` (Domain.Impl, `Common/Messaging/DomainEventHandlerRegistration.cs`);
  `AddDomain` calls it with the Domain.Impl assembly. `InProcessDomainEventDispatcher : IDomainEventDispatcher` (scoped, `TaskPilot.Infrastructure.Messaging`).
- The activity entry actor is the event's actor; `OccurredAt` of the entry is the event's `OccurredAt`.

### Events (all `sealed record ... : IDomainEvent`, namespace `TaskPilot.Domain.Tasks.TaskItems`)

```csharp
TaskCreated(TaskItemId TaskItemId, ProjectId ProjectId, TaskNumber Number, Actor Reporter, DateTimeOffset OccurredAt)   // existing
TaskStatusChanged(TaskItemId TaskItemId, TaskStatus From, TaskStatus To, Actor ChangedBy, DateTimeOffset OccurredAt, Score? Score = null)
TaskAssigned(TaskItemId TaskItemId, Actor Assignee, Actor By, DateTimeOffset OccurredAt)
TaskReassigned(TaskItemId TaskItemId, Actor From, Actor To, Actor By, DateTimeOffset OccurredAt)   // existing
TaskBlocked(TaskItemId TaskItemId, string Reason, Actor BlockedBy, DateTimeOffset OccurredAt)             // existing (do not store Reason)
TaskUnblocked(TaskItemId TaskItemId, Actor UnblockedBy, DateTimeOffset OccurredAt)                          // existing
CommentAdded(TaskItemId TaskItemId, CommentId CommentId, Actor Author, DateTimeOffset OccurredAt)  // existing; reply-to is NOT on the event: handler loads the task/comment for `replyTo`
CommentEdited(TaskItemId TaskItemId, CommentId CommentId, Actor Editor, DateTimeOffset OccurredAt)
TaskDetailsEdited(TaskItemId TaskItemId, bool TitleChanged, bool DescriptionChanged, Actor By, DateTimeOffset OccurredAt)
AttachmentAdded(TaskItemId TaskItemId, AttachmentId AttachmentId, string FileName, long SizeBytes, Actor By, DateTimeOffset OccurredAt)
TaskLinkAdded(TaskItemId TaskItemId, TaskLinkId LinkId, TaskItemId TargetTaskId, LinkType LinkType, Actor By, DateTimeOffset OccurredAt)
TaskLinkRemoved(TaskItemId TaskItemId, TaskLinkId LinkId, TaskItemId TargetTaskId, LinkType LinkType, Actor By, DateTimeOffset OccurredAt)
```

The actor member of the existing events is `Reporter`, `ChangedBy`, `BlockedBy`, `UnblockedBy`, `Author`, `By` (TaskReassigned) as shown. For `TaskStatusChanged`
the score is non-null only for Backlog to ToDo (manual or refined promotion). `CommentAdded` has no `ReplyTo`: WS1 loads the task through the
repository and reads `comment.ReplyTo` (or requests an event change).

### TaskItem signatures (WS2 services call these)

```csharp
Result EditDetails(string? title, string? description, Actor by, DateTimeOffset now)
Result Assign(Actor assignee, Actor by, DateTimeOffset now)
Result<TaskLink> AddLink(TaskItemId target, Actor by, DateTimeOffset now, LinkType linkType = LinkType.RelatesTo)
Result RemoveLink(TaskLinkId linkId, Actor by, DateTimeOffset now)
Result<Attachment> AddAttachment(AttachmentId id, string? fileName, string? contentType, long sizeBytes, long maxSizeBytes,
                                 string? storageKey, UserId uploadedBy, DateTimeOffset now)   // event actor = Actor.Human(uploadedBy)
Result EditComment(CommentId commentId, Actor editor, string? body, DateTimeOffset now)      // unchanged signature; event only when the trimmed body differs
```

`Attachment.Create` is internal and takes the id first. `Move` raises nothing. Unchanged: every other TaskItem signature.

### Storage port, options, adapter (WS2)

```csharp
namespace TaskPilot.Domain.Common.Storage;                         // Domain.Contracts
public interface IAttachmentStorage
{
    Task<StoredAttachment> SaveAsync(ProjectId projectId, TaskItemId taskId, AttachmentId attachmentId,
                                     Stream content, long maxBytes, CancellationToken cancellationToken = default);
    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default);   // null = missing; throws ArgumentException on a malformed key
    Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default);              // compensation only, idempotent
}
public sealed record StoredAttachment(string StorageKey, long BytesWritten);
public sealed class AttachmentSizeLimitExceededException : Exception;   // thrown by SaveAsync when the stream passes maxBytes
public static class AttachmentStorageKey { string Create(ProjectId, TaskItemId, AttachmentId); bool IsValid(string? key); }

namespace TaskPilot.Infrastructure.Attachments;                    // Infrastructure.Impl, public
public sealed class AttachmentOptions { const string SectionName = "Attachments"; const long DefaultMaxSizeBytes = 10485760;
                                        string? RootPath; long MaxSizeBytes = 10485760; string ResolveRootPath(); }
public sealed class LocalFileAttachmentStorage : IAttachmentStorage   // singleton, constructor takes IOptions<AttachmentOptions>
```

Registered in `AddInfrastructure`: `IAttachmentStorage` (singleton) and `IOptions<AttachmentOptions>` bound to `Attachments`. WS2 flow: `AttachmentId.New()`,
`SaveAsync` (catch `AttachmentSizeLimitExceededException` -> 413), `AddAttachment(id, ..., stored.StorageKey, ...)` with `stored.BytesWritten` as `sizeBytes`,
save; on a domain or save failure `DeleteAsync(stored.StorageKey)`. A key read from the database is always valid; a corrupt row would make `OpenReadAsync` throw `ArgumentException` (treat as content missing).

### Enum and errors

`ActivityType`: `TaskCreated 0, StatusChanged 1, Assigned 2, Reassigned 3, Blocked 4, Unblocked 5, CommentAdded 6, RefinementEvaluated 7,
AgentRunStarted 8, AgentRunFinished 9, DetailsEdited 10, CommentEdited 11, AttachmentAdded 12, LinkAdded 13, LinkRemoved 14`.
`TaskErrors.AttachmentNotFound` (`Tasks.AttachmentNotFound`, NotFound), `TaskErrors.AttachmentContentMissing` (`Tasks.AttachmentContentMissing`, NotFound),
`TaskErrors.LinkTargetInvalid` (`Tasks.LinkTargetInvalid`, Validation -> 400). `Tasks.AttachmentTooLarge` stays Validation and is mapped to 413 by the Api.

### Contract field names (WS2 DTOs, WS3 types)

- `ActivityType` enum: the 15 names above, in that order. `ActivityEntry.data`: `string` (JSON text, see activity.md).
- `TaskLink`: `id, targetTaskId, linkType, targetKey, targetTitle, targetStatus` (all required; `targetStatus` is `TaskStatus`).
- `IncomingTaskLink`: `id` (the link id on the source task), `sourceTaskId, sourceKey, sourceTitle, sourceStatus, linkType`.
- `Task`: new required `linkedFrom: IncomingTaskLink[]` (next to `links`).
- `TaskCard`: new required `linkCount: integer >= 0` (outgoing + incoming), `blockedByOpen: integer >= 0` (incoming `Blocks` links whose source is not Done).
- `UploadAttachment`: responses 201, 400, 401, 404, 409 (`Projects.Archived`), 413 (`Tasks.AttachmentTooLarge`), 429; `x-max-size-bytes: 10485760` unchanged.
- `AddLink`: 201, 400 (`Tasks.SelfLink`, `Tasks.LinkTargetInvalid`), 401, 404, 409 (`Tasks.DuplicateLink`, `Projects.Archived`), 429; no If-Match.
- `RemoveLink`: unchanged (If-Match required: 412, 428; 404 `Tasks.LinkNotFound`).
- `DownloadAttachment`: 200 with `Content-Disposition: attachment; filename="<ascii fallback>"; filename*=UTF-8''<pct-encoded>`, `Content-Type` stored,
  `X-Content-Type-Options: nosniff`, `Content-Length`; 404 with `Tasks.NotFound`, `Tasks.AttachmentNotFound` or `Tasks.AttachmentContentMissing`; no Range.
- `ListTaskActivity`: newest first, ties by `id` descending.
- Conventions error table rows added: `Tasks.AttachmentNotFound` 404, `Tasks.AttachmentContentMissing` 404, `Tasks.LinkTargetInvalid` 400; `Tasks.AttachmentTooLarge` 413 row extended.

### Activity table (binding; full text and rules in `docs/domain/activity.md`)

All `data` start with `"v":1`; optional fields omitted when absent; enums by name; ids lowercase "D".

| # | Type | Fields |
|---|---|---|
| 0 | TaskCreated | `key` |
| 1 | StatusChanged | `from`, `to`, `score?` |
| 2 | Assigned | `assignee` (ref: `kind`, `id?`, `name?`) |
| 3 | Reassigned | `from` (ref), `to` (ref) |
| 4 | Blocked | none (reason NOT stored) |
| 5 | Unblocked | none |
| 6 | CommentAdded | `commentId`, `replyTo?` |
| 7-9 | reserved for 3.6/3.7 | not written |
| 10 | DetailsEdited | `fields` (`"title"`, `"description"`) |
| 11 | CommentEdited | `commentId` |
| 12 | AttachmentAdded | `attachmentId`, `fileName`, `sizeBytes` |
| 13 | LinkAdded | `linkId`, `targetTaskId`, `targetKey?`, `linkType` |
| 14 | LinkRemoved | `linkId`, `targetTaskId`, `targetKey?`, `linkType` |

## Requests for changes outside owned files

- Lead (C6): migration and `db/init/010-schema.sql` regeneration for `CK_ActivityEntries_Type` (0..9 -> 0..14); `docs/db/schema.md` line for ActivityEntries Type; `ActivityEntries.Data` is `nvarchar(max)`, fits A4 (recorded in activity.md).
- Lead: `docs/api/coverage.md` implementation status and the "Domain changes requested" prune (not edited here by rule).
- Lead/WS1: `CommentAdded` carries no `ReplyTo`; WS1 reads it from the loaded comment. If WS1 prefers it on the event, that is a Contracts change to request (small: a trailing `CommentId? ReplyTo = null`).
- Lead: `docs/architecture/messaging.md` and `state-machines/task-status.md` (WS1) and `docs/adr/README.md` (rows for 0086, 0087, 0088).
- WS2: the runtime `ProducesResponseType` and DTOs must carry the new contract fields, or the runtime-vs-contract parity (schemas, if checked later) will differ; today's parity test (operations and authorization) stays green.
