# WS1 report - Activity handlers (task 3.4)

Branch: `Pablovide/feat-attachments-activity-ws1`. The final commit is the one that adds this report (see `git log -1`).

## Summary

Twelve activity handlers in `Domain.Impl/Tasks/Activity` turn the task events into one `ActivityEntry` each, in the same unit of work, with
the `data` JSON of `docs/domain/activity.md` v1 built by one internal serializer. They are found by WS0's assembly scan (no DI line). Tests
cover every handler, the one-handler-per-event scan, and a no-SQL run of `AddDomain` plus the real dispatcher. `messaging.md`,
`task-status.md` (G4 activity side closed, agent-run side open for 3.7) and `rule-coverage.md` are updated, and ADR 0089 is written. No
deviation from `activity.md`.

## Files

- Code (`src/TaskPilot.Domain.Impl/Tasks/Activity/`): `ActivityData.cs` (serializer), `ActivityActorRef.cs` (the `ref` shape plus name
  lookup), `ActivityEntryWriter.cs` (create + add, key resolution), and the twelve `<Event>ActivityHandler.cs`.
- Tests: `Domain.Tests/Tasks/Activity/{ActivityHandlerTests,ActivityHandlerScanTests,FakeActivityEntryRepository}.cs`,
  `Api.Tests/Infrastructure/ActivityHandlersDispatchTests.cs`; one small edit of `Domain.Tests/Common/Conventions/DependencyConventionTests.cs`
  (see DECISION D1).
- Docs: `docs/architecture/messaging.md`, `docs/architecture/state-machines/task-status.md`, `docs/domain/rule-coverage.md` (A-10 row),
  `docs/adr/0089-activity-entries-written-by-in-process-handlers.md`, this report.

## Decisions implemented

A2 (handlers by scan, failure semantics, idempotency per event instance), A4 (twelve handlers, schema, actor, no token usage), A10 (handler
tests, scan test), A11 (docs), C4 (`Task<Result>`), C13 (link keys from the source project key and the target number), C14 (seeder
expectations below). ADR 0089 (Accepted).

### Handler table (as built)

| Event | Handler | `ActivityType` | Actor | `data` fields (after `v:1`) |
|---|---|---|---|---|
| `TaskCreated` | `TaskCreatedActivityHandler` | TaskCreated (0) | `Reporter` | `key` |
| `TaskStatusChanged` | `TaskStatusChangedActivityHandler` | StatusChanged (1) | `ChangedBy` | `from`, `to`, `score?` |
| `TaskAssigned` | `TaskAssignedActivityHandler` | Assigned (2) | `By` | `assignee` (ref: `kind`, `id?`, `name?`) |
| `TaskReassigned` | `TaskReassignedActivityHandler` | Reassigned (3) | `By` | `from` (ref), `to` (ref) |
| `TaskBlocked` | `TaskBlockedActivityHandler` | Blocked (4) | `BlockedBy` | none (reason not stored) |
| `TaskUnblocked` | `TaskUnblockedActivityHandler` | Unblocked (5) | `UnblockedBy` | none |
| `CommentAdded` | `CommentAddedActivityHandler` | CommentAdded (6) | `Author` | `commentId`, `replyTo?` |
| `CommentEdited` | `CommentEditedActivityHandler` | CommentEdited (11) | `Editor` | `commentId` |
| `TaskDetailsEdited` | `TaskDetailsEditedActivityHandler` | DetailsEdited (10) | `By` | `fields` (`title`, `description`) |
| `AttachmentAdded` | `AttachmentAddedActivityHandler` | AttachmentAdded (12) | `By` | `attachmentId`, `fileName`, `sizeBytes` |
| `TaskLinkAdded` | `TaskLinkAddedActivityHandler` | LinkAdded (13) | `By` | `linkId`, `targetTaskId`, `targetKey?`, `linkType` |
| `TaskLinkRemoved` | `TaskLinkRemovedActivityHandler` | LinkRemoved (14) | `By` | same as LinkAdded |

All entries: `OccurredAt` = event time, `TokenUsage` null, property order exactly as the table, optional fields omitted.

## Tests added

- `ActivityHandlerTests` (Domain.Tests, facts and theories): per handler the entry type, actor, `OccurredAt`, null token usage, `v = 1`,
  the exact property names in order, values; `score` present or absent; name snapshot present, omitted for an unknown user, agent ref with
  `kind` only; `replyTo` read from the loaded comment and missing task; `targetKey` resolved (`TP-43`) and omitted when the target is
  unknown; a failed `TaskCreated` lookup writes nothing; non-ASCII/quote file name round trip; every case asserts the distinctive task
  title, description, comment body and block reason never appear in the JSON; handlers add only the entry and raise no events.
- `ActivityHandlerScanTests`: each of the twelve events has exactly one handler, none beyond those twelve in the namespace, none for the
  agent types, one interface per handler.
- `ActivityHandlersDispatchTests` (Api.Tests/Infrastructure, because Domain.Tests has no dispatcher or `ServiceProvider`): `AddDomain` + the
  real `InProcessDomainEventDispatcher` + in-memory repositories; `TaskCreated` + `TaskStatusChanged` give two entries in order with the
  event times; a real aggregate's own events (create, assign, comment, edit details) give four entries in order with no body or title text.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (from `src/`) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1294 passed, Api.Tests 189 passed, 0 failed |
| `web/` lint, typecheck, build, raw-colour grep | NOT RUN: WS1 touches no web file |
| Playwright | NOT RUN: needs the stack and the other workstreams; the lead runs it |

## DECISION items

- D1 `Domain.Tasks.Activity` is added as a third allowed cross-module namespace in `DependencyConventionTests` (Tasks, Projects, Identity
  only), because the handlers need the project key and a display name. Rejected: widening the event payloads with the key and the name
  (Contracts change, outside this workstream) and putting the lookups behind a new port (an extra abstraction for two reads). The test
  file is not in my owned list; the change is four lines and was required for the build to be green.
- D2 Handlers are `public sealed` (not internal): the repo has no `InternalsVisibleTo`, and the tests construct them.
- D3 `TaskCreated` with an unloadable project returns a failed Result and writes no entry (schema requires `key`); every other lookup miss
  only omits its optional field and still writes.
- D4 Serializer: `Utf8JsonWriter` with literal camelCase names instead of `JsonSerializerContext` (see ADR 0089). Non-ASCII is escaped by
  the default encoder (allowed by activity.md: clients parse JSON).
- D5 `CommentAdded` reads `replyTo` from the loaded task (no event change requested).
- D6 `Assigned`/`Reassigned` write refs with the display-name snapshot from `IUserRepository`, as activity.md D10.

## Findings worth the lead's attention

- **Same-timestamp ties are arbitrary.** `ListTaskActivity` breaks ties by `Id` descending and `ActivityEntryId` is a random Guid. Entries
  from one unit of work that share `OccurredAt` therefore appear in random order. Single commands raise one event, so it is invisible
  there, but it is real for the demo seeder (below). Documented in `messaging.md` and ADR 0089.
- **Seeder (C14), what it produces now.** The seeder saves once through `IUnitOfWork`, so for each seeded task the handlers write, all with
  the same `OccurredAt` (`clock.UtcNow`, one reading per task): Backlog task: `TaskCreated` (admin, `TP-n`); ToDo: + `StatusChanged`
  Backlog to ToDo with the score (admin) and, when assigned, `Assigned` (assignee ref, by admin); Doing: + `StatusChanged` ToDo to Doing
  (assignee); Review: + `StatusChanged` Doing to Review; Done: + `StatusChanged` Review to Done (admin); blocked task: + `Blocked`
  (no reason). No comments, links, attachments or edits. Because the times are identical the timeline order within a task is random.
  Entries of the Agent-assigned task show the agent ref (`kind` only). `DemoDataSeederTests` still pass.

## Requests for changes outside owned files

- Lead, `DemoDataSeeder.cs`: give each step a distinct, increasing timestamp (for example `now.AddMinutes(k)` per step and a spread of
  creation times across tasks, with the entries of a task in the past and in order); add a comment or two (one reply, one edited), one
  `Blocks` link between two tasks of the same project and maybe one edited title, so the timeline shows more than status moves.
- Lead (optional, any time): if exact ordering inside one millisecond ever matters, give `ActivityEntryId` a monotonic generation or add
  a sequence column for the tie-break; WS1 does not need it.
- Lead: `docs/adr/README.md` row for 0089; `docs/api/coverage.md` as already requested by WS0.
