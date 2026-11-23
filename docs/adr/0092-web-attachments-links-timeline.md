# ADR 0092 - Web: attachments, links and the activity timeline

- Status: Accepted
- Date: 2026-11-23
- Implements: A7, A8, C9, C15 of task 3.4 (`docs/orchestration/attachments-activity/contract.md`)
- Relates to: [0080](0080-client-write-path-etag-and-optimistic-board-move.md), [0082](0082-board-drag-and-drop-with-dnd-kit.md), [0084](0084-task-detail-writes.md), [0088](0088-activity-data-schema-v1.md)

## Context

The task detail page must show links (both directions), attachments with upload and download, and a real activity timeline, and the
board card must show link indicators. The access token lives in memory and is sent as a bearer header (ADR 0057), so a plain
`<a href>` cannot download a protected file, and `fetch` has no upload progress.

## Decision

- **Download = blob through the shared wrapper.** `downloadAttachment` calls `requestBlob` (the same `execute` as every request:
  bearer, single-flight 401 refresh, one retry, problem+json errors). The browser download is an object URL clicked through a
  temporary `<a download>`, revoked right after. The name is `filename*` of `Content-Disposition`, then `filename`, then the list name.
  Rejected: a signed URL (new server surface) and a plain link (no bearer).
- **Upload = XHR with progress, kept in `lib/api/client.ts`.** `uploadAttachment` builds the multipart `FormData` (no Content-Type
  header, the browser sets the boundary), sends the bearer token and reproduces the 401 behaviour of `execute`: one refresh, one retry
  with the same `FormData`, else clear token and go to `/login`. Errors become the same `ApiError`; a network failure is a `TypeError`,
  so `describeWriteError` words it as usual. Rejected: fetch streams (no portable upload progress) and a second HTTP wrapper.
- **One parsing module.** `lib/activity.ts` is the only code that reads `ActivityEntry.data` (pure, never throws): sentences for all
  15 types, a generic line for unknown types, unparsable data or another `v`, plus `formatBytes` and the relative / absolute time
  helpers. The UI never touches the JSON.
- **Client size checks match the server.** Over 10485760 bytes or empty is refused before any request with the server's
  `Tasks.AttachmentTooLarge` detail text word for word.
- **Invalidation.** Link and upload mutations (and every existing task write, through `invalidateTask`) invalidate the task detail,
  comments, activity, attachments and the board (cards show `linkCount` / `blockedByOpen`); AddLink / RemoveLink also refresh the other
  task (its `linkedFrom` and activity). Mutations return the invalidation promise so the next If-Match write has a fresh ETag.
- **Links.** Outgoing links can be removed (RemoveLink with the task ETag); incoming links are shown read-only with a caption,
  because RemoveLink is addressed to the source task. The incoming `RelatesTo` group is "Related from".
- **Board card.** `TaskCard` shows the link icon + count and a "Blocked by n" Badge in a footer row only when the numbers are > 0. It
  is a code-only addition (Figma 8:292 / 15:293 has no slot).

## Consequences

- Downloads hold the file in memory (max 10 MiB): acceptable at the limit the contract sets.
- Upload progress restarts at 0 after a token refresh retry.
- The uploader is shown by display name through the project members list (the `Attachment` DTO carries only the user id); a user who
  left the project shows as "Teammate".
