# ADR 0161 - Timeline entries for the unassignment and the sync on Done

- Status: Accepted
- Date: 2026-12-27
- Relates to: [0088](0088-activity-data-schema-v1.md), [0089](0089-activity-entries-written-by-in-process-handlers.md),
  [0158](0158-a-move-into-backlog-or-todo-unassigns-the-task.md), [0160](0160-every-move-to-done-queues-a-repository-sync.md)

## Context

A move into Backlog or ToDo removes the assignee, and a move to Done requests a repository sync. The timeline showed only the move,
so nobody could see who had been unassigned or that a sync was requested. The check constraint `CK_ActivityEntries_Type` is generated
from the `ActivityType` enum, so new types need a migration.

These entries have the same time as the `StatusChanged` entry of their move. The timeline broke such ties by the entry id, a random
Guid, so the lines of one move came out in either order.

## Decision

- Append `Unassigned = 21` (`{from, reason}`) and `RepositorySyncRequested = 22` (`{coalesced}`). The migration
  `ActivityTypeUnassignedAndSyncRequested` widens the check constraint; no data changes.
- `TaskUnassignedActivityHandler` writes `Unassigned` from `TaskUnassigned`. The missing-context escalation raises no such event, so it
  writes no such entry.
- `QueueRepositorySyncOnTaskDone` writes `RepositorySyncRequested` itself, in the unit of work of the move, because only it knows
  whether the request was coalesced. It writes nothing when there is no sync to request (no link, archived project).
- `ListTaskActivity` orders by time, then by type, then by id, all descending. A higher type number counts as newer at the same instant,
  so both new entries follow their move.

## Options considered

- A sequence column for the order: rejected for now, a schema change on every row for a tie that the type already settles.
- Give the second entry a slightly later time: rejected, the entry time is the time of the event.
- A domain event `RepositorySyncRequested` with its own handler: rejected, an extra event with one reader and no other use.
- Record only requests that queue a sync: rejected, a task closed while a sync is pending would look as if it had asked for nothing.

## Consequences

- Moves made before this change have no such entries; nothing is backfilled.
- `Down` of the migration fails while entries of the new types exist, because the narrower constraint refuses them.
- A new type that shares its time with another entry gets its place from its number.
