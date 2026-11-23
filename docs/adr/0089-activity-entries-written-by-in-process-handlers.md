# ADR 0089 - Activity entries written by in-process handlers

- Status: Accepted
- Date: 2026-11-23
- Implements: A4, C4, C13, C14 of task 3.4 (`docs/orchestration/attachments-activity/contract.md`)
- Relates to: [0018](0018-domain-events-then-in-process-handlers.md), [0086](0086-in-process-domain-event-dispatching.md), [0088](0088-activity-data-schema-v1.md)

## Context

The task timeline needs one `ActivityEntry` per meaningful change, atomic with the change itself (ADR 0018). The dispatcher (ADR 0086)
and the schema of `Data` (ADR 0088) exist; this ADR records how the entries are produced.

## Decision

- **One handler per event.** Twelve public sealed classes in `Domain.Impl/Tasks/Activity`, named `<Event>ActivityHandler`, each an
  `IDomainEventHandler<TEvent>` found by the assembly scan (no DI line): `TaskCreated`, `TaskStatusChanged`, `TaskAssigned`,
  `TaskReassigned`, `TaskBlocked`, `TaskUnblocked`, `CommentAdded`, `CommentEdited`, `TaskDetailsEdited`, `AttachmentAdded`,
  `TaskLinkAdded`, `TaskLinkRemoved`. Rejected: one handler with a `switch` over all events (it would need a common event interface and
  hides which event writes what; a test now asserts exactly one handler per event).
- **Exactly one entry, nothing else.** A handler calls `ActivityEntry.Create(taskId, event actor, type, data, tokenUsage: null,
  event.OccurredAt)` and `IActivityEntryRepository.AddAsync`. It never saves, never raises events and never changes another
  aggregate. A failed `Create` is returned as the handler's failed `Result` (logged and ignored by the dispatcher, ADR 0086).
- **Idempotency.** The unit of work never dispatches the same event instance twice and a handler only adds a new row, so an event
  yields one entry. No de-duplication query is made (a failed unit of work is discarded as a whole).
- **Data is built by one serializer.** The internal `ActivityData` writes schema v1 with `Utf8JsonWriter` (compact, camelCase names
  written literally, `v` first, optional fields omitted, enums by name, lowercase "D" Guids). Its methods take only the allowed
  values (ids, status names, score, file name and size, link type, key, field flags, an actor reference), so a comment body, a
  description, a title or a block reason cannot reach the JSON. Rejected: `JsonSerializerContext` with DTO records (more types for a
  dozen tiny objects, and omission rules per property attribute are harder to read than twelve short methods).
- **What is never stored:** comment bodies (added or edited), task descriptions and titles, block reasons, reassignment instructions
  and notes, file contents, storage keys, passwords, tokens. Stored: ids, status names, the score, the file name and size, the link
  type, task keys, changed field names, and the display name of a person as a snapshot.
- **Actor rules.** The entry actor is the event's actor: `Reporter` (created), `ChangedBy`, `By` (assigned, reassigned, details,
  attachment, links), `BlockedBy`, `UnblockedBy`, `Author`, `Editor`. `TokenUsage` is null (human and system actions; 3.6 fills it for
  agent entries). For `Assigned` and `Reassigned` the assignee, `from` and `to` are written as references (`kind`, `id?`, `name?`);
  the name comes from `IUserRepository` and is omitted when the user is not found (a lookup never fails a write).
- **Keys.** `TaskCreated` stores `<ProjectKey>-<Number>` read through `IProjectRepository`; if the project cannot be loaded the handler
  returns a failed Result and writes nothing (the schema requires `key`; it cannot happen with a committed project). The link
  handlers load the source task and the target task, then the source project, and store `targetKey` as the project key plus the
  target number (same project, A6); when anything is missing the entry is written without `targetKey`.
- **Comment reply-to.** `CommentAdded` has no reply-to; the handler reads it from the comment of the (tracked, in-memory) task. If the
  task or comment is not found it writes the entry without `replyTo`.
- **Ordering.** Entries take the event's `OccurredAt` and events are handled in raise order, so entries of one unit of work are added
  in that order. `ListTaskActivity` orders newest first by `OccurredAt`, ties by `Id` descending. Because `ActivityEntryId` is a random
  Guid, entries with the same `OccurredAt` have no meaningful order; commands raise one event each, so this only affects bulk writers
  such as the demo seeder, which must use distinct timestamps (reported to the lead).
- **Module boundary.** The handlers read the Projects and Identity ports (project key, display name), so `Domain.Tasks.Activity` becomes the third
  orchestrator namespace allowed to span modules in `DependencyConventionTests` (next to the task commands and the access guard, ADR 0070 and
  0074), limited to Tasks, Projects and Identity.
- **Agent types 7-9** have no handler; tasks 3.6 and 3.7 add theirs with schema rows in `docs/domain/activity.md`.

## Consequences

- Every write path of tasks (create, move, promote, assign, reassign, block, unblock, comment, edit, upload, link) produces its
  timeline line automatically, in the same transaction, with no change in the services.
- A handler bug (exception) aborts the write: the price of atomicity (ADR 0018). Business-level lookup misses are absorbed.
- Adding an event type means: an event, a handler, a row in `activity.md` and a test; the scan test lists the expected set.
