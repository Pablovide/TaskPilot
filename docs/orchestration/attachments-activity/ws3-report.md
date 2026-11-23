# WS3 report - Web: links, attachments, activity timeline, card indicators

Branch: `Pablovide/feat-attachments-activity-ws3`. Last commit: see `git log -1` on the branch (the report is committed with the final commit).

## Summary

The task detail page now has a Links section (both directions, add and remove), an Attachments section (list, download, upload with
progress, drag and drop) and a real Activity timeline built from `lib/activity.ts`. The board card shows a link count and a
"Blocked by n" tag. Everything was built against the contract only (WS2 is not in this tree), so no run against a live API happened.

## Files

- `web/src/lib/api/types.ts` (contract fields, `Attachment`, `IncomingTaskLink`, `TokenUsage`, `AddLinkRequest`, ActivityType 10-14),
  `client.ts` (`addLink`, `removeLink`, `listAttachments`, `uploadAttachment` XHR, `downloadAttachment`, `requestBlob`,
  `fileNameFromDisposition`), `tasks.ts` (`attachments` key, `useTaskAttachments`, `useProjectBoard`), `taskMutations.ts`
  (`useAddLink`, `useRemoveLink`, `useUploadAttachment`), `saveAttachment.ts` (new).
- `web/src/lib/activity.ts` (new, pure).
- `web/src/components/task/`: `LinksSection`, `LinkTaskDialog`, `AttachmentsSection`, `ActivityTimeline`, `shared.ts` (new);
  `CommentsSection.tsx` (comment `id`s only).
- `web/src/app/(app)/projects/[projectId]/tasks/[taskId]/page.tsx` (blocks moved into components).
- `web/src/components/ui/TaskCard.tsx`, `board/BoardCard.tsx`, `ui/icons.tsx` (`LinkIcon`, `PaperclipIcon`, `UploadIcon`,
  `DownloadIcon`), `ui/index.ts` (exports).
- `docs/design/components.md` (4 rows), `docs/adr/0092-web-attachments-links-timeline.md`, this report.

## Decisions implemented

A7, A8, C9, C15, C1 (Figma NOT RUN: not signed in; `docs/ui-design-system.md` and existing screens used). Types: the new `TaskLink`,
`Task.linkedFrom`, `TaskCard.linkCount/blockedByOpen` fields are optional in the web types so the client still works if it meets an
older API; the contract marks them required.

## Tests added

No Playwright specs (WS4 owns `web/e2e/**`). Self-check of `lib/activity.ts` in a scratch script (Node 26 type stripping, outside the
repo): 23 sentence cases + 12 `formatBytes` + 7 relative-time cases, all pass. The cases are in the table below for WS4.

## Verification

| Command (from `web/`) | Result |
| --- | --- |
| `npm ci` | OK |
| `npm run lint` | pass, 0 problems |
| `npm run typecheck` | pass |
| `npm run build` | pass (all routes) |
| grep touched `.ts/.tsx` for `#hex`, `rgb(`, `hsl(`, `-[` | 0 hits |
| scratch `activity.ts` check script | ALL OK |
| merge `feat/attachments-activity` | clean, no conflicts |
| re-run after merge and follow-up: lint, typecheck, build, colour grep | pass, 0 hits |
| Playwright suite, dotnet build/test/format | NOT RUN (web-only workstream; no API in this tree; backend untouched) |

## UI for WS4

### Task detail, meta panel (`<aside aria-label="Task details">`)

- Heading level 2 **"Links"** (was "Linked tasks"; no existing spec used it). Empty text: **"No linked tasks"**.
- Outgoing group headings (h3 + `ul[aria-label]` with the same text): **"Blocks"**, **"Depends on"**, **"Relates to"**. Incoming:
  **"Blocked by"**, **"Depended on by"**, **"Related from"**. Each row: link to the task page with text = key (`TP-3`), a status
  Badge (`Backlog`...`Done`), the title as text.
- Remove button (outgoing only): accessible name **"Remove link to TP-3 (blocks)"** (words: blocks / depends on / relates to),
  visible text "Remove". Opens a dialog titled **"Remove link"** (message "Remove the link: TP-1 blocks TP-3? The other task is not
  changed."), buttons **"Cancel"** (autofocus) and **"Remove link"**. Success status: **"Removed the link to TP-3"**.
- Incoming caption when any incoming link exists: "Links from other tasks are removed on the task that created them." Incoming rows
  have no button.
- Button **"+ Link task"** opens the dialog **"Link a task"** (description "Search the tasks of this project by key or title."):
  `select` labelled **"Link type"** (options "Relates to" (default), "Blocks", "Depends on"; values `RelatesTo`, `Blocks`, `DependsOn`),
  `combobox` labelled **"Search tasks"** (placeholder "Key or title"), `listbox` named **"Matching tasks"** with `option`s (text:
  key, title, status), status line "No task selected" / **"Selected: TP-3 Title"**, "No matching tasks", "Loading tasks…", buttons
  **"Cancel"** and **"Add link"** (disabled until an option is selected). Keys: ArrowDown/Up (wrap), Home/End, Enter selects the active
  option (never submits), first Escape clears a non-empty search, Escape again closes the dialog. Server error: inline text in the
  dialog (`describeWriteError`). Success status message: **"Linked TP-3 (blocks)"**.
- The current task and the targets already linked with the SAME type are not listed.
- Section heading level 2 **"Attachments"** (`section[aria-labelledby=attachments-heading]`). Empty: **"No attachments"**; loading
  "Loading attachments…"; error "Could not load attachments." + Retry. Row: file name, then "240 KB · Uploader name · 12 Oct 2026"
  (uploader = `uploaderDisplayName` from the API, which sends "Unknown user" itself). Download button accessible name **"Download design.pdf"**. Button **"+ Upload"** (disabled while
  uploading) clicks the hidden `input[type=file]` with `aria-label` **"Attachment file"** (use `setInputFiles` on it; several files
  upload one after the other). Drag a file over the section: `data-dragging` attribute, text "Drop the file to upload it".
- Progress: `role="progressbar"` named **"Uploading design.pdf"**, `aria-valuemin=0`, `aria-valuemax=100`, `aria-valuenow`; text
  "Uploading design.pdf… 40%".
- StatusMessage texts: success **"Uploaded design.pdf"**; failure (danger, role alert) **"Could not upload design.pdf: <message>"**; client
  refusal **"big.bin: The attachment exceeds the maximum allowed size of 10485760 bytes."** (> 10485760 bytes) and **"empty.txt: The
  attachment is empty. Choose a file with content."** (0 bytes), both sent without a request; download failure "Could not download X: <message>".
  Download saves with the `Content-Disposition` name (else the list name).

### Activity (`section` with h2 **"Activity"**, unchanged heading and states)

"Loading activity…", "Could not load activity." + Retry, "No activity yet". Entries are `li` in an `ol`, newest first. Each: Avatar
(`role=img`, name = actor display name, or "AI Agent"), actor name, sentence, `<time dateTime=<ISO> title="23 Nov 2026, 12:00 UTC">`
with relative text ("just now", "5 min ago", "3 h ago", "2 d ago", then "10 Nov 2026"). Comment entries: the sentence is an `<a
href="#comment-<id>">`; comments are `li#comment-<id>` (top-level and replies). Token chip (Badge) "N tokens" when `tokenUsage` is
present.

### Board card

Footer row only when `linkCount > 0` or `blockedByOpen > 0`: icon + count with sr-only text **"1 link"** / **"n links"**, and a Badge
**"Blocked by n"**.

### Activity sentence table (`describeActivity(entry).sentence`, shown after the actor name; self-checked)

| type | data | sentence |
| --- | --- | --- |
| TaskCreated | `{"v":1,"key":"TP-12"}` | created TP-12 |
| StatusChanged | `{"v":1,"from":"ToDo","to":"Doing"}` | moved from ToDo to Doing |
| StatusChanged | `{"v":1,"from":"Backlog","to":"ToDo","score":5}` | set score 5 and moved to ToDo |
| Assigned | assignee `{kind:"Human",name:"Ada"}` | assigned this to Ada |
| Reassigned | from Ada, to `{kind:"Agent"}` | reassigned from Ada to AI Agent |
| Blocked | `{"v":1}` | flagged this as blocked |
| Unblocked | `{"v":1}` | cleared the block |
| CommentAdded | `{"v":1,"commentId":"c1"}` | commented (commentId `c1`) |
| CommentEdited | `{"v":1,"commentId":"c2"}` | edited a comment (commentId `c2`) |
| DetailsEdited | fields `["title"]` / `["description"]` / `["title","description"]` | edited the title / edited the description / edited the title and the description |
| AttachmentAdded | fileName `design.pdf`, sizeBytes 245760 | uploaded design.pdf (240 KB) |
| LinkAdded | targetKey TP-3, linkType Blocks | linked TP-3 (blocks) |
| LinkAdded | no targetKey, DependsOn | linked another task (depends on) |
| LinkRemoved | targetKey TP-3, Blocks | removed the link to TP-3 (blocks) |
| AgentRunStarted | `{"v":1}` | started an agent run |
| unknown type `FutureType` | any | recorded an activity |
| StatusChanged | `not json` | recorded an activity |
| StatusChanged | `{"v":2,...}` | recorded an activity |
| Blocked | `` (empty) | flagged this as blocked |
| Blocked | `{"v":2}` | recorded an activity |
| TaskCreated | `null` or `[]` | recorded an activity |

`formatBytes`: 0 -> "0 B", 1023 -> "1023 B", 1024 -> "1 KB", 1536 -> "1.5 KB", 245760 -> "240 KB", 1048575 -> "1 MB", 10485760 ->
"10 MB", -5 / NaN -> "0 B". `formatRelativeTime(iso, now)` with now = 2026-11-23T12:00Z: 11:59:40 -> "just now", 11:55 -> "5 min ago",
09:00 -> "3 h ago", 11-21 -> "2 d ago", 11-10 -> "10 Nov 2026", future -> "just now", invalid -> "". `lib/activity.ts` has no imports, so
`e2e/logic.spec.ts` can import it by relative path.

### Write hooks and invalidation

Every task write already ended in `invalidateTask` (detail, comments, activity, board) or, for `useMoveTask`, invalidated detail,
activity and board in `onSettled`. Changed: `invalidateTask` now also invalidates the new attachments query; `useCreateTask` now also
invalidates the new task's activity key (it did not). Unchanged and already correct: `useUpdateTask`, `useAssignTask`,
`useBlockTask`, `useUnblockTask`, `useAddComment`, `useEditComment`, `useMoveTask`. New: `useAddLink` (also refreshes the target
task's detail and activity), `useRemoveLink` (same, via `targetTaskId`), `useUploadAttachment`.

## DECISION items

- Incoming `RelatesTo` label: "Related from" (stored directionally; separate group shows who owns the link). Rejected: merging it
  into "Relates to".
- Incoming links have no remove button, plus one caption; RemoveLink belongs to the source task. Rejected: removing from the target page.
- Upload over XHR in `client.ts` with its own 401 refresh + one retry (same `FormData`), `Accept` header now only defaulted in `send`
  so blob downloads can send `*/*`. Rejected: a second wrapper, fetch streams.
- Follow-up after merging `feat/attachments-activity` (84b4815): the Attachment DTO now has a required `uploaderDisplayName`; the section shows it and the `useProjectMembers` lookup and the "Teammate" fallback are gone. Web types re-checked against `src/TaskPilot.Api/Contracts/Tasks` (TaskLinkDto, IncomingTaskLinkDto, TaskCard, AttachmentDto, TaskDto.LinkedFrom): all names match; `TaskLink.target*`, `Task.linkedFrom` and `Attachment.uploaderDisplayName` are now required in the web types. `TaskCard.linkCount/blockedByOpen` stay optional in the web type only because `e2e/logic.spec.ts` (WS4) builds TaskCard fixtures without them and would stop compiling; WS4 can add the fields to its fixtures and the lead can then make them required.
- `formatBytes`: binary units, one decimal dropped when ".0", rounding that reaches 1024 moves up a unit.
- Types with no fields (Blocked, Unblocked, agent types) keep their sentence when `data` is empty or not JSON (pre-3.4 rows); wrong `v`
  gives the generic line for every type; field-bearing types without usable fields give the generic line.
- Comment sentence is "commented" also for replies (A7 text); `replyTo` is ignored.
- Client refusal messages: too large = the server's `Tasks.AttachmentTooLarge` detail verbatim; empty = "The attachment is empty. Choose a
  file with content." (the server's `Tasks.AttachmentInvalid` text is not in the contract).
- Upload failure and success go only through the StatusMessage live region (no inline alert, to avoid two alerts).
- Card indicator is a code-only addition (Figma has no slot, C1); "Blocked by n" uses the warning Badge tone so it differs from the
  danger "Blocked" state.
- Optional showcase page additions (`app/dev/components`) not done.
- Date display stays UTC (existing task-page decision).

## Requests for changes outside owned files

None.
