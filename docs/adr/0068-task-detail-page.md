# ADR 0068 - Read-only task detail page

- Status: Proposed
- Date: 2026-10-28

## Context

Board cards were not clickable. The walking skeleton needs a page per task (`/projects/{projectId}/tasks/{taskId}`) showing the task, its comments and its activity, without any write action yet.

## Decision

- The page is a client component fed by three TanStack Query hooks (`useTask`, `useTaskComments`, `useTaskActivity`) over `GET tasks/{id}`, `/comments` and `/activity`. Comments and activity follow `nextCursor` until exhausted, so the page shows the whole history.
- A board card is linked by making its title a `next/link` whose `::after` covers the card. The card stays one interactive element (no nested links or buttons) and shows the focus ring through `has-focus-visible`.
- Actions that are not built (edit, reassign, link, upload, flag blocked, comment box) are rendered disabled with the description "Available in a later iteration".
- Display names come from the API (`projectName`, `reporterDisplayName`, `assigneeDisplayName`, `authorDisplayName`, `actorDisplayName`); the web never resolves user ids itself.
- A 404 (missing or inaccessible task) renders a "Task not found" state with a link back to the board.

## Options considered

- Whole `<article>` as the link: rejected, it would wrap the avatar and badges in an anchor and break reading order for screen readers.
- Paged "load more" for comments: rejected for now, task threads are small and the contract maximum page is 200.
- Show the Figma agent-run panel and task memory: rejected, no API exists for them in this iteration.

## Consequences

- Reassignment history shows "AI Agent" / "Teammate" because the DTO carries actors without names.
- Linked tasks show a short id until the DTO carries the target key and title.
- Adding write actions later means enabling the disabled controls and adding mutations; the read hooks stay.
